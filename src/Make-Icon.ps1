# 生成应用图标 icon.ico（256x256，PNG 压缩格式，Windows Vista 以上支持）
$ErrorActionPreference = 'Stop'
try { Add-Type -AssemblyName System.Drawing } catch { Add-Type -AssemblyName System.Drawing.Common }

$size = 256
$bmp = New-Object System.Drawing.Bitmap($size, $size, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
$g = [System.Drawing.Graphics]::FromImage($bmp)
$g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
$g.Clear([System.Drawing.Color]::Transparent)

# 背景：深色圆角方块
$rect = New-Object System.Drawing.Rectangle(10, 10, 236, 236)
$d = 104
$path = New-Object System.Drawing.Drawing2D.GraphicsPath
$path.AddArc($rect.X, $rect.Y, $d, $d, 180, 90)
$path.AddArc($rect.Right - $d, $rect.Y, $d, $d, 270, 90)
$path.AddArc($rect.Right - $d, $rect.Bottom - $d, $d, $d, 0, 90)
$path.AddArc($rect.X, $rect.Bottom - $d, $d, $d, 90, 90)
$path.CloseFigure()
$bgBrush = New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(22, 27, 34))
$g.FillPath($bgBrush, $path)

# 分支线
$lineColor = [System.Drawing.Color]::FromArgb(237, 242, 247)
$pen = New-Object System.Drawing.Pen($lineColor, 13)
$pen.StartCap = [System.Drawing.Drawing2D.LineCap]::Round
$pen.EndCap = [System.Drawing.Drawing2D.LineCap]::Round
$g.DrawLine($pen, 74, 84, 74, 172)

$curve = New-Object System.Drawing.Drawing2D.GraphicsPath
$curve.AddBezier(74, 112, 74, 146, 118, 152, 150, 152)
$curvePen = New-Object System.Drawing.Pen($lineColor, 13)
$curvePen.StartCap = [System.Drawing.Drawing2D.LineCap]::Round
$curvePen.EndCap = [System.Drawing.Drawing2D.LineCap]::Round
$g.DrawPath($curvePen, $curve)

# 三个节点
$dotBrush = New-Object System.Drawing.SolidBrush($lineColor)
$g.FillEllipse($dotBrush, 58, 52, 32, 32)
$g.FillEllipse($dotBrush, 58, 172, 32, 32)
$accentBrush = New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(63, 185, 80))
$g.FillEllipse($accentBrush, 154, 136, 32, 32)

$g.Dispose()

$ms = New-Object System.IO.MemoryStream
$bmp.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png)
$png = $ms.ToArray()
$ms.Dispose()
$bmp.Dispose()

$out = Join-Path $PSScriptRoot 'icon.ico'
$fs = [System.IO.File]::Create($out)
$bw = New-Object System.IO.BinaryWriter($fs)
# ICONDIR
$bw.Write([UInt16]0)      # reserved
$bw.Write([UInt16]1)      # type = icon
$bw.Write([UInt16]1)      # count
# ICONDIRENTRY
$bw.Write([Byte]0)        # width 256
$bw.Write([Byte]0)        # height 256
$bw.Write([Byte]0)        # colors
$bw.Write([Byte]0)        # reserved
$bw.Write([UInt16]1)      # planes
$bw.Write([UInt16]32)     # bpp
$bw.Write([UInt32]$png.Length)
$bw.Write([UInt32]22)     # offset
$bw.Write($png)
$bw.Flush()
$bw.Dispose()
$fs.Dispose()
Write-Output ("icon written: " + $out + " (" + (Get-Item $out).Length + " bytes)")