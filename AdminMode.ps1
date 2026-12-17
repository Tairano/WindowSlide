# Optional approval for a single, protected interactive copy of WindowSlide.
# Run in Windows PowerShell 5.1 on Windows x64. Check makes no changes.
[CmdletBinding()]
param(
    [ValidateSet('Check','Install','Remove')][string]$Mode='Check',
    [ValidatePattern('^[0-9a-fA-F]{64}$')][string]$ExpectedHash,
    [string]$ExpectedUser
)
$ErrorActionPreference='Stop'
if(![Environment]::Is64BitProcess -or $PSVersionTable.PSEdition -ne 'Desktop'){
    throw 'Use 64-bit Windows PowerShell 5.1.'
}
$user=[Security.Principal.WindowsIdentity]::GetCurrent()
$sid=$user.User.Value
if($ExpectedUser -and $ExpectedUser -ne $sid){throw 'Use the same interactive Windows account.'}
$isAdmin=([Security.Principal.WindowsPrincipal]::new($user)).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
if($Mode -ne 'Check' -and !$isAdmin){throw 'Run this operation from an administrator Windows PowerShell.'}

$pf=[Environment]::GetFolderPath([Environment+SpecialFolder]::ProgramFiles)
$root=[IO.Path]::GetFullPath((Join-Path $pf 'WindowSlide'))
if([IO.Path]::GetDirectoryName($root) -ne $pf -or [IO.Path]::GetFileName($root) -ne 'WindowSlide'){
    throw 'Unexpected install location.'
}
$exe=Join-Path $root 'WindowSlide.exe'
$projectFile=Join-Path $root 'Project.txt'
$taskName='WindowSlide-'+$sid
$marker='WindowSlide protected interactive launch'
$source=Join-Path $PSScriptRoot 'bin\WindowSlide.exe'
$reg='HKCU:\Software\WindowSlide'

function Assert-WindowSlideFolder {
    $entry=Get-Item -LiteralPath $root -Force
    if(!$entry.PSIsContainer -or $entry.FullName -ne $root -or ($entry.Attributes -band [IO.FileAttributes]::ReparsePoint)){
        throw 'Unsafe installation directory.'
    }
    $items=@($entry)+@(Get-ChildItem -LiteralPath $root -Force)
    foreach($item in $items){
        if($item.FullName -notin @($root,$exe,$projectFile) -or ($item.Attributes -band [IO.FileAttributes]::ReparsePoint)){
            throw 'Unrecognized file in the installation directory.'
        }
        $acl=Get-Acl -LiteralPath $item.FullName
        if($acl.GetOwner([Security.Principal.SecurityIdentifier]).Value -notin 'S-1-5-32-544','S-1-5-18'){
            throw 'Unexpected file owner. An administrator must own the installed files.'
        }
        foreach($rule in $acl.GetAccessRules($true,$true,[Security.Principal.SecurityIdentifier])){
            # Write, append, write attributes, delete child, delete, WRITE_DAC and WRITE_OWNER.
            if($rule.AccessControlType -eq 'Allow' -and $rule.IdentityReference.Value -notin 'S-1-5-32-544','S-1-5-18' -and
               ([int]$rule.FileSystemRights -band 0xD0156)){throw 'Untrusted write access to the installed program.'}
        }
    }
}

$scheduler=New-Object -ComObject Schedule.Service
$scheduler.Connect()
$folder=$scheduler.GetFolder('\')
$old=$null
try{$old=$folder.GetTask($taskName)}catch{
    if(($_.Exception.HResult -band 0xffff) -notin 2,3){throw}
}
if($old){
    $d=$old.Definition
    if($d.RegistrationInfo.Description -ne $marker -or $d.Triggers.Count -ne 0 -or $d.Actions.Count -ne 1 -or
       $d.Actions.Item(1).Path -ne $exe -or $d.Actions.Item(1).Arguments -ne '--approved' -or
       $d.Actions.Item(1).WorkingDirectory -ne $root){throw 'Another registration already uses this name.'}
}
$installed=Test-Path -LiteralPath $root
if($installed){Assert-WindowSlideFolder}
if($Mode -ne 'Check' -and $installed -and !$old){throw 'Install folder already exists without its registration.'}

if($Mode -eq 'Remove'){
    if($old -and $old.State -eq 4){throw 'Exit WindowSlide from its tray menu before removal.'}
    if($old){$folder.DeleteTask($taskName,0)}
    if($installed){
        Assert-WindowSlideFolder
        if(Test-Path -LiteralPath $exe){Remove-Item -LiteralPath $exe}
        if(Test-Path -LiteralPath $projectFile){Remove-Item -LiteralPath $projectFile}
        [IO.Directory]::Delete($root,$false)
    }
    if(Test-Path -LiteralPath $reg){Set-ItemProperty -LiteralPath $reg -Name 'UseApprovedCopy' -Type DWord -Value 0}
    return
}

$binary=[IO.File]::ReadAllBytes($source)
$sha=[Security.Cryptography.SHA256]::Create()
try{$hash=[BitConverter]::ToString($sha.ComputeHash($binary)).Replace('-','')}finally{$sha.Dispose()}
if($ExpectedHash -and $hash -ne $ExpectedHash){throw 'The build changed after approval was requested.'}
if([Diagnostics.FileVersionInfo]::GetVersionInfo($source).ProductName -ne 'WindowSlide'){throw 'Build WindowSlide first.'}

# Demand-only. This contains no schedule, trigger, stored password or caller arguments.
$definition=$scheduler.NewTask(0)
$definition.RegistrationInfo.Description=$marker
$definition.Principal.UserId=$sid
$definition.Principal.LogonType=3
$definition.Principal.RunLevel=1
$definition.Settings.AllowDemandStart=$true
$definition.Settings.DisallowStartIfOnBatteries=$false
$definition.Settings.StopIfGoingOnBatteries=$false
$definition.Settings.ExecutionTimeLimit='PT0S'
$definition.Settings.MultipleInstances=2
$definition.Settings.Priority=5
$definition.Settings.Hidden=$false
$action=$definition.Actions.Create(0)
$action.Path=$exe
$action.WorkingDirectory=$root
$action.Arguments='--approved'
if($definition.Triggers.Count -ne 0 -or $definition.Actions.Count -ne 1){throw 'Bad launch definition.'}
# Only administrators or SYSTEM may change the registered action or binary.
$taskAcl='O:BAG:BAD:P(A;;FA;;;SY)(A;;FA;;;BA)(A;;GRGX;;;'+$sid+')'
$directoryAcl=[Security.AccessControl.DirectorySecurity]::new()
$directoryAcl.SetSecurityDescriptorSddlForm('O:BAG:BAD:P(A;OICI;FA;;;SY)(A;OICI;FA;;;BA)(A;OICI;FRFX;;;BU)')
$fileAcl=[Security.AccessControl.FileSecurity]::new()
$fileAcl.SetSecurityDescriptorSddlForm('O:BAG:BAD:P(A;;FA;;;SY)(A;;FA;;;BA)(A;;FRFX;;;BU)')
if($Mode -eq 'Check'){
    [pscustomobject]@{Target=$exe;SHA256=$hash;ProtectedFolder=$installed;Registered=[bool]$old;Triggers=$definition.Triggers.Count}
    return
}

if($old -and $old.State -eq 4){throw 'Exit WindowSlide from its tray menu before updating the protected copy.'}
$created=$false
$registered=$false
try{
    if(!$installed){
        [void][IO.Directory]::CreateDirectory($root,$directoryAcl)
        $created=$true
    }
    Assert-WindowSlideFolder
    [IO.File]::WriteAllBytes($exe,$binary)
    [IO.File]::SetAccessControl($exe,$fileAcl)
    [IO.File]::WriteAllText($projectFile,$PSScriptRoot,[Text.Encoding]::UTF8)
    $metaAcl=[Security.AccessControl.FileSecurity]::new()
    $metaAcl.SetSecurityDescriptorSddlForm('O:BAG:BAD:P(A;;FA;;;SY)(A;;FA;;;BA)(A;;FR;;;BU)')
    [IO.File]::SetAccessControl($projectFile,$metaAcl)
    Assert-WindowSlideFolder
    if((Get-FileHash -LiteralPath $exe -Algorithm SHA256).Hash -ne $hash){throw 'Protected copy verification failed.'}
    $flags=if($old){20}else{18} # update or create, TASK_DONT_ADD_PRINCIPAL_ACE
    $entry=$folder.RegisterTaskDefinition($taskName,$definition,$flags,$sid,$null,3,$taskAcl)
    $registered=$true
    if(!$entry.Enabled -or $entry.Definition.Triggers.Count -ne 0 -or $entry.Definition.Actions.Item(1).Path -ne $exe){
        throw 'Launch registration failed verification.'
    }
    if(!(Test-Path -LiteralPath $reg)){[void](New-Item -Path $reg)}
    Set-ItemProperty -LiteralPath $reg -Name 'RequestAdmin' -Type DWord -Value 0
    Set-ItemProperty -LiteralPath $reg -Name 'UseApprovedCopy' -Type DWord -Value 1
}catch{
    if($created){
        if($registered){$folder.DeleteTask($taskName,0)}
        Assert-WindowSlideFolder
        if(Test-Path -LiteralPath $exe){Remove-Item -LiteralPath $exe}
        if(Test-Path -LiteralPath $projectFile){Remove-Item -LiteralPath $projectFile}
        [IO.Directory]::Delete($root,$false)
    }
    throw
}
