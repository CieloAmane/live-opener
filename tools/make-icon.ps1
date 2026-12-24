# 橙の丸に再生マークの app.ico を作る
param([string]$Out)
Add-Type -AssemblyName System.Drawing
$pngs = foreach ($s in 16,24,32,48,64,256) {
  $b = New-Object System.Drawing.Bitmap $s,$s
  $g = [System.Drawing.Graphics]::FromImage($b); $g.SmoothingMode = 'AntiAlias'
  $g.FillEllipse((New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(226,104,28))), 0, 0, $s-1, $s-1)
  $pts = [System.Drawing.PointF[]]@((New-Object System.Drawing.PointF ($s*0.38),($s*0.27)),(New-Object System.Drawing.PointF ($s*0.38),($s*0.73)),(New-Object System.Drawing.PointF ($s*0.76),($s*0.5)))
  $g.FillPolygon([System.Drawing.Brushes]::White, $pts); $g.Dispose()
  $m = New-Object System.IO.MemoryStream; $b.Save($m, [System.Drawing.Imaging.ImageFormat]::Png); $b.Dispose()
  ,@($s, $m.ToArray())
}
$ms = New-Object System.IO.MemoryStream; $w = New-Object System.IO.BinaryWriter $ms
$w.Write([uint16]0); $w.Write([uint16]1); $w.Write([uint16]$pngs.Count)
$off = 6 + 16 * $pngs.Count
foreach ($p in $pngs) { $d = [byte]($p[0] % 256); $w.Write($d); $w.Write($d); $w.Write([byte]0); $w.Write([byte]0); $w.Write([uint16]1); $w.Write([uint16]32); $w.Write([uint32]$p[1].Length); $w.Write([uint32]$off); $off += $p[1].Length }
foreach ($p in $pngs) { $w.Write([byte[]]$p[1]) }
[System.IO.File]::WriteAllBytes($Out, $ms.ToArray())
