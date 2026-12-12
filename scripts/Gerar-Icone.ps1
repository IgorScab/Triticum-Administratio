# Render the same wheat mark for Windows, WPF and the installer.
$ErrorActionPreference='Stop'
Add-Type -AssemblyName PresentationCore,WindowsBase
$src=(Resolve-Path "$PSScriptRoot/..").Path
$brush=[Windows.Media.BrushConverter]::new()
$burgundy=$brush.ConvertFromString('#641E32')
$stem=$brush.ConvertFromString('#D8AC60')
$grain=$brush.ConvertFromString('#F2D397')
$light=$brush.ConvertFromString('#FFF0C5')
function Render-Mark([int]$size) {
    $visual=[Windows.Media.DrawingVisual]::new()
    $g=$visual.RenderOpen()
    $g.PushTransform([Windows.Media.ScaleTransform]::new($size/64.0,$size/64.0))
    $g.DrawRoundedRectangle($burgundy,$null,[Windows.Rect]::new(1,1,62,62),13,13)
    $g.DrawGeometry($stem,$null,[Windows.Media.Geometry]::Parse('M30.6,28 L33.4,28 33.4,53.8 30.6,55 Z'))
    $g.DrawGeometry($light,$null,[Windows.Media.Geometry]::Parse('M32,9 C24,18 27,23 32,27 C37,23 40,18 32,9 Z'))
    foreach($offset in 0,12) {
        $g.PushTransform([Windows.Media.TranslateTransform]::new(0,$offset))
        $g.DrawGeometry($grain,$null,[Windows.Media.Geometry]::Parse('M16,21 C25,21 31,26 32,35 C23,35 17,30 16,21 Z'))
        $g.DrawGeometry($stem,$null,[Windows.Media.Geometry]::Parse('M48,19 C39,20 33,25 32,33 C41,33 47,28 48,19 Z'))
        $g.Pop()
    }
    $g.Pop();$g.Close()
    $bitmap=[Windows.Media.Imaging.RenderTargetBitmap]::new($size,$size,96,96,[Windows.Media.PixelFormats]::Pbgra32)
    $bitmap.Render($visual)
    $png=[Windows.Media.Imaging.PngBitmapEncoder]::new()
    $png.Frames.Add([Windows.Media.Imaging.BitmapFrame]::Create($bitmap))
    $buffer=[IO.MemoryStream]::new()
    try {$png.Save($buffer);return ,$buffer.ToArray()}finally{$buffer.Dispose()}
}
$sizes=@(16,20,24,32,40,48,64,128,256)
$images=@{}
foreach($size in $sizes){$images[$size]=Render-Mark $size}
[IO.File]::WriteAllBytes((Join-Path $src 'Desktop/Marca.png'),$images[256])
[IO.File]::WriteAllBytes((Join-Path $src 'installer/Marca.png'),$images[64])
$writer=[IO.BinaryWriter]::new([IO.File]::Create((Join-Path $src 'Desktop/Art.ico')))
try {
    $writer.Write([uint16]0);$writer.Write([uint16]1);$writer.Write([uint16]$sizes.Count)
    $offset=6+16*$sizes.Count
    foreach($size in $sizes){
        $dimension=[byte]($size % 256)
        $writer.Write($dimension);$writer.Write($dimension);$writer.Write([uint16]0)
        $writer.Write([uint16]1);$writer.Write([uint16]32)
        $writer.Write([uint32]$images[$size].Length);$writer.Write([uint32]$offset)
        $offset+=$images[$size].Length
    }
    foreach($size in $sizes){$writer.Write([byte[]]$images[$size])}
} finally {$writer.Dispose()}
