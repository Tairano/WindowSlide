param([switch]$TestsOnly)
$ErrorActionPreference='Stop'
$root=$PSScriptRoot
Push-Location -LiteralPath $root
try {
    $compiler=Join-Path $env:SystemRoot 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
    if(!(Test-Path -LiteralPath $compiler)){throw 'The Windows .NET Framework x64 compiler is required.'}
    if(!(Test-Path -LiteralPath "$root\bin")){ [void](New-Item -ItemType Directory -Path "$root\bin") }
    if(!$TestsOnly){
        & $compiler /nologo /target:winexe /optimize+ /codepage:65001 /platform:x64 /win32icon:WindowSlide.ico /out:bin\WindowSlide.exe src\*.cs
        if($LASTEXITCODE -ne 0){throw 'WindowSlide build failed'}
    }
    & $compiler /nologo /target:exe /optimize+ /codepage:65001 /platform:x64 /out:bin\Checks.exe tests\Checks.cs tests\PageChecks.cs tests\DesktopChecks.cs tests\OverviewChecks.cs src\Overview.cs src\OverviewShortcut.cs src\Touchpad.cs src\Windows.cs src\DesktopPage.cs src\Transfer.cs src\Surface.cs src\Gesture.cs
    if($LASTEXITCODE -ne 0){throw 'Test build failed'}
    & $compiler /nologo /target:exe /optimize+ /codepage:65001 /platform:x64 /out:bin\Probe.exe tests\Probe.cs src\Touchpad.cs
    if($LASTEXITCODE -ne 0){throw 'Probe build failed'}
    & $compiler /nologo /target:exe /optimize+ /codepage:65001 /platform:x64 /out:bin\FocusCheck.exe tests\FocusCheck.cs src\Foreground.cs src\Windows.cs src\DesktopPage.cs src\Transfer.cs
    if($LASTEXITCODE -ne 0){throw 'Activation test build failed'}
    & $compiler /nologo /target:exe /optimize+ /codepage:65001 /platform:x64 /out:bin\FocusLab.exe tests\FocusLab.cs src\Windows.cs src\DesktopPage.cs src\Transfer.cs
    if($LASTEXITCODE -ne 0){throw 'Cross-process focus test build failed'}
    & $compiler /nologo /target:exe /optimize+ /codepage:65001 /platform:x64 /out:bin\Inspect.exe tests\Inspect.cs src\Windows.cs src\DesktopPage.cs src\Transfer.cs
    if($LASTEXITCODE -ne 0){throw 'Window inspection build failed'}
    & $compiler /nologo /target:exe /optimize+ /codepage:65001 /platform:x64 /unsafe /out:bin\Align.exe tests\Align.cs src\Windows.cs src\DesktopPage.cs src\Transfer.cs src\Surface.cs
    if($LASTEXITCODE -ne 0){throw 'Alignment check build failed'}
    if(!$TestsOnly){Get-Item -LiteralPath "$root\bin\WindowSlide.exe" | Select-Object FullName,Length,LastWriteTime}
} finally {Pop-Location}
