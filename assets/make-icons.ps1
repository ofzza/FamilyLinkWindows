# Makes the icon files for Windows from icon.svg. Only needed after changing that, or the colours:
#   powershell -STA -File make-icons.ps1
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName PresentationCore, WindowsBase
$kite = [Windows.Media.Geometry]::Parse(([xml](Get-Content "$PSScriptRoot\icon.svg" -Raw)).svg.path.d)

# The kite alone is hardly visible at 16 pixels, above all on a dark taskbar. So it is white on a coloured square.
function Get-Png([Windows.Media.Color]$Colour, [int]$Size) {
  $visual = New-Object Windows.Media.DrawingVisual
  $drawing = $visual.RenderOpen()
  $drawing.PushTransform((New-Object Windows.Media.ScaleTransform ($Size / 24), ($Size / 24)))
  $drawing.DrawRoundedRectangle((New-Object Windows.Media.SolidColorBrush $Colour), $null, (New-Object Windows.Rect 0, 0, 24, 24), 5, 5)
  $drawing.PushTransform((New-Object Windows.Media.ScaleTransform 0.8, 0.8, 12, 12))
  # A little thicker than in the file
  $drawing.DrawGeometry([Windows.Media.Brushes]::White, (New-Object Windows.Media.Pen ([Windows.Media.Brushes]::White), 0.6), $kite)
  $drawing.Close()
  $image = New-Object Windows.Media.Imaging.RenderTargetBitmap $Size, $Size, 96, 96, ([Windows.Media.PixelFormats]::Pbgra32)
  $image.Render($visual)
  $encoder = New-Object Windows.Media.Imaging.PngBitmapEncoder
  $encoder.Frames.Add([Windows.Media.Imaging.BitmapFrame]::Create($image))
  $stream = New-Object IO.MemoryStream
  $encoder.Save($stream)
  , $stream.ToArray()
}

# An icon file is a list of the sizes, followed by the images.
function Write-Icon([string]$Name, [Windows.Media.Color]$Colour) {
  $sizes = 16, 20, 24, 32, 40, 48, 64, 256
  $images = @($sizes | ForEach-Object { , (Get-Png $Colour $_) })
  $stream = New-Object IO.MemoryStream
  $writer = New-Object IO.BinaryWriter $stream
  foreach ($number in 0, 1, $sizes.Count) { $writer.Write([uint16]$number) }
  $offset = 6 + 16 * $sizes.Count
  for ($i = 0; $i -lt $sizes.Count; $i++) {
    # 256 is written as 0.
    foreach ($number in ($sizes[$i] % 256), ($sizes[$i] % 256), 0, 0) { $writer.Write([byte]$number) }
    foreach ($number in 1, 32) { $writer.Write([uint16]$number) }
    foreach ($number in $images[$i].Length, $offset) { $writer.Write([uint32]$number) }
    $offset += $images[$i].Length
  }
  foreach ($image in $images) { $writer.Write([byte[]]$image) }
  [IO.File]::WriteAllBytes("$PSScriptRoot\$Name", $stream.ToArray())
}

Write-Icon 'icon.ico' ([Windows.Media.Color]::FromRgb(0, 120, 212))
Write-Icon 'icon-attention.ico' ([Windows.Media.Color]::FromRgb(202, 80, 16))
