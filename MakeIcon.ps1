Add-Type -AssemblyName System.Drawing
$ErrorActionPreference='Stop'
$path=Join-Path $PSScriptRoot 'WindowSlide.ico'
$seq=16,20,24,32,40,48,64,128,256
$bin=[Collections.Generic.List[byte[]]]::new()
foreach($n in $seq){
  $im=[Drawing.Bitmap]::new($n,$n,[Drawing.Imaging.PixelFormat]::Format32bppArgb)
  $g=[Drawing.Graphics]::FromImage($im)
  $g.SmoothingMode='AntiAlias'
  $g.ScaleTransform([single]($n/64),[single]($n/64))
  $curve=[Drawing.Drawing2D.GraphicsPath]::new()
  $curve.AddArc(1,1,26,26,180,90)
  $curve.AddArc(37,1,26,26,270,90)
  $curve.AddArc(37,37,26,26,0,90)
  $curve.AddArc(1,37,26,26,90,90)
  $curve.CloseFigure()
  $fill=[Drawing.Drawing2D.LinearGradientBrush]::new([Drawing.Rectangle]::new(0,0,64,64),[Drawing.Color]::FromArgb(34,49,91),[Drawing.Color]::FromArgb(10,9,35),[single]55)
  $g.FillPath($fill,$curve)
  $cyan=[Drawing.SolidBrush]::new([Drawing.Color]::FromArgb(62,238,245))
  $pink=[Drawing.SolidBrush]::new([Drawing.Color]::FromArgb(255,102,193))
  $white=[Drawing.SolidBrush]::new([Drawing.Color]::FromArgb(226,247,255))
  $g.FillPolygon($cyan,[Drawing.Point[]]@([Drawing.Point]::new(8,15),[Drawing.Point]::new(32,15),[Drawing.Point]::new(21,49),[Drawing.Point]::new(8,49)))
  $g.FillPolygon($pink,[Drawing.Point[]]@([Drawing.Point]::new(43,15),[Drawing.Point]::new(56,15),[Drawing.Point]::new(56,49),[Drawing.Point]::new(32,49)))
  $g.FillPolygon($white,[Drawing.Point[]]@([Drawing.Point]::new(36,14),[Drawing.Point]::new(40,14),[Drawing.Point]::new(28,50),[Drawing.Point]::new(24,50)))
  $buf=[IO.MemoryStream]::new()
  $im.Save($buf,[Drawing.Imaging.ImageFormat]::Png);$bin.Add($buf.ToArray())
  foreach($item in @($curve,$cyan,$pink,$white,$fill,$g,$im,$buf)){$item.Dispose()}
}
$bw=[IO.BinaryWriter]::new([IO.File]::Open($path,[IO.FileMode]::Create))
try{
  $bw.Write([uint16]0);$bw.Write([uint16]1);$bw.Write([uint16]$seq.Count)
  $at=6+16*$seq.Count
  foreach($i in 0..($seq.Count-1)){
    $dim=[byte]($seq[$i]%256)
    $bw.Write($dim);$bw.Write($dim);$bw.Write([uint16]0);$bw.Write([uint16]1);$bw.Write([uint16]32)
    $bw.Write([int32]$bin[$i].Length);$bw.Write([int32]$at)
    $at+=$bin[$i].Length
  }
  foreach($img in $bin){$bw.Write($img)}
}finally{$bw.Dispose()}
