param([string]$Source, [string]$OutDir)
Add-Type -AssemblyName System.Drawing
$src=[Drawing.Bitmap]::new($Source); $crop=[Drawing.Rectangle]::new(252,252,750,750)
$b=[Drawing.Bitmap]::new(384,384,[Drawing.Imaging.PixelFormat]::Format32bppArgb)
$g=[Drawing.Graphics]::FromImage($b); $g.InterpolationMode='HighQualityBicubic'; $g.DrawImage($src,[Drawing.Rectangle]::new(0,0,384,384),$crop,'Pixel'); $g.Dispose()
for($y=0;$y -lt 384;$y++){for($x=0;$x -lt 384;$x++){ $c=$b.GetPixel($x,$y); $m=[Math]::Max($c.R,[Math]::Max($c.G,$c.B))
 $a=[Math]::Clamp(($m-48)/207.0,0,1)
 if($a -le 0){$b.SetPixel($x,$y,[Drawing.Color]::FromArgb(0,255,255,255))}else{$k=255.0/$m;$b.SetPixel($x,$y,[Drawing.Color]::FromArgb([int]($a*255),[int][Math]::Min(255,$c.R*$k),[int][Math]::Min(255,$c.G*$k),[int][Math]::Min(255,$c.B*$k)))} }}

$pngs=foreach($s in 16,24,32,48,64,128,256){
 $t=[Drawing.Bitmap]::new($s,$s,[Drawing.Imaging.PixelFormat]::Format32bppArgb); $g=[Drawing.Graphics]::FromImage($t); $g.SmoothingMode='AntiAlias'; $g.InterpolationMode='HighQualityBicubic'
 $r=[Math]::Max(3,$s*0.22)*2; $p=[Drawing.Drawing2D.GraphicsPath]::new(); $w=$s-1
 $p.AddArc(0,0,$r,$r,180,90);$p.AddArc($w-$r,0,$r,$r,270,90);$p.AddArc($w-$r,$w-$r,$r,$r,0,90);$p.AddArc(0,$w-$r,$r,$r,90,90);$p.CloseFigure()
 $br=[Drawing.Drawing2D.LinearGradientBrush]::new([Drawing.Point]::new(0,$s),[Drawing.Point]::new($s,0),[Drawing.Color]::FromArgb(40,10,110),[Drawing.Color]::FromArgb(4,3,20)); $g.FillPath($br,$p)
 $m=[int]($s*0.06); $g.DrawImage($b,[Drawing.Rectangle]::new($m,$m,$s-2*$m,$s-2*$m)); $g.Dispose()
 $ms=[IO.MemoryStream]::new(); $t.Save($ms,[Drawing.Imaging.ImageFormat]::Png); [pscustomobject]@{S=$s;D=$ms.ToArray()} }
[IO.File]::WriteAllBytes("$OutDir\icon.png",($pngs|?{$_.S -eq 128}).D); $pngs=@($pngs|?{$_.S -le 256})
$w=[IO.BinaryWriter]::new([IO.File]::Create("$OutDir\app.ico")); $w.Write([uint16]0);$w.Write([uint16]1);$w.Write([uint16]$pngs.Count); $off=6+16*$pngs.Count
foreach($p in $pngs){$d=[byte]($p.S % 256);$w.Write($d);$w.Write($d);$w.Write([uint16]0);$w.Write([uint16]1);$w.Write([uint16]32);$w.Write([uint32]$p.D.Length);$w.Write([uint32]$off);$off+=$p.D.Length}
foreach($p in $pngs){$w.Write([byte[]]$p.D)}; $w.Dispose(); $src.Dispose()
