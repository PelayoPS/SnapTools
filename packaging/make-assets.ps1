<#
.SYNOPSIS
  Dibuja el icono de SnapTools en todos los tamaños: el .ico del ejecutable y los PNG del paquete MSIX.
.DESCRIPTION
  El diseño (cuadrado azul redondeado con un visor blanco) está aquí y no en un archivo de dibujo: cada
  tamaño se calcula en píxeles enteros para que las líneas queden nítidas también a 16 px. Los archivos
  generados se guardan en el repositorio; solo hay que ejecutarlo si cambia el diseño.
.EXAMPLE
  pwsh packaging/make-assets.ps1
#>
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing

$root = Split-Path $PSScriptRoot
$assets = Join-Path $root 'src/SnapTools.App/Assets'
$icoPath = Join-Path $assets 'SnapTools.ico'
New-Item -ItemType Directory -Force $assets | Out-Null

function New-RoundedRect([single]$x, [single]$y, [single]$w, [single]$h, [single]$r) {
    $path = [System.Drawing.Drawing2D.GraphicsPath]::new()
    $d = 2 * $r
    $path.AddArc($x, $y, $d, $d, 180, 90)
    $path.AddArc($x + $w - $d, $y, $d, $d, 270, 90)
    $path.AddArc($x + $w - $d, $y + $h - $d, $d, $d, 0, 90)
    $path.AddArc($x, $y + $h - $d, $d, $d, 90, 90)
    $path.CloseFigure()
    $path
}

# $canvas = lado de la imagen; $size = lado del icono, centrado (en los mosaicos queda margen alrededor).
function New-Icon([int]$canvas, [int]$size = $canvas) {
    $bitmap = [System.Drawing.Bitmap]::new($canvas, $canvas, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $g = [System.Drawing.Graphics]::FromImage($bitmap)
    $g.SmoothingMode = 'AntiAlias'
    $g.PixelOffsetMode = 'Half'
    $o = [math]::Floor(($canvas - $size) / 2)
    $g.TranslateTransform($o, $o)

    $margin = [math]::Floor($size / 32)
    $side = $size - 2 * $margin
    $back = New-RoundedRect $margin $margin $side $side ($size * 0.22)
    $area = [System.Drawing.RectangleF]::new(0, 0, $size, $size)
    $blue = [System.Drawing.Drawing2D.LinearGradientBrush]::new($area,
        [System.Drawing.Color]::FromArgb(0x1E, 0x90, 0xE8), [System.Drawing.Color]::FromArgb(0x00, 0x64, 0xB4), [single]90)
    $g.FillPath($blue, $back)

    # Visor: cuatro esquinas en píxeles enteros y un punto central.
    $inset = [int][math]::Round($size * 0.25)
    $len = [int][math]::Max(3, [math]::Round($size * 0.19))
    $th = [int][math]::Max(1, [math]::Round($size * 0.07))
    $end = $size - $inset
    $white = [System.Drawing.Brushes]::White
    foreach ($cx in 0, 1) {
        foreach ($cy in 0, 1) {
            $hx = $cx ? $end - $len : $inset
            $hy = $cy ? $end - $th : $inset
            $vx = $cx ? $end - $th : $inset
            $vy = $cy ? $end - $len : $inset
            $g.FillRectangle($white, $hx, $hy, $len, $th)
            $g.FillRectangle($white, $vx, $vy, $th, $len)
        }
    }
    if ($size -lt 20) {
        $g.FillRectangle($white, $size / 2 - 1, $size / 2 - 1, 2, 2) # un círculo de 2 px se quedaría en gris
    }
    else {
        $dot = [single]($size -lt 24 ? 4 : $size * 0.2)
        $g.FillEllipse($white, [single](($size - $dot) / 2), [single](($size - $dot) / 2), $dot, $dot)
    }
    $g.Dispose()
    $bitmap
}

function Get-Png([System.Drawing.Bitmap]$bitmap) {
    $stream = [System.IO.MemoryStream]::new()
    $bitmap.Save($stream, [System.Drawing.Imaging.ImageFormat]::Png)
    , $stream.ToArray()
}

# Imagen de un .ico clásico: BITMAPINFOHEADER, píxeles BGRA de abajo arriba y máscara de 1 bit a cero.
function Get-Dib([System.Drawing.Bitmap]$bitmap) {
    $n = $bitmap.Width
    $maskStride = [int]([math]::Ceiling($n / 32) * 4)
    $stream = [System.IO.MemoryStream]::new()
    $w = [System.IO.BinaryWriter]::new($stream)
    $w.Write([uint32]40); $w.Write([int32]$n); $w.Write([int32](2 * $n)); $w.Write([uint16]1); $w.Write([uint16]32)
    $w.Write([uint32]0); $w.Write([uint32]($n * $n * 4 + $n * $maskStride)); $w.Write([byte[]]::new(16))
    for ($y = $n - 1; $y -ge 0; $y--) {
        for ($x = 0; $x -lt $n; $x++) { $w.Write([int32]$bitmap.GetPixel($x, $y).ToArgb()) }
    }
    $w.Write([byte[]]::new($n * $maskStride))
    , $stream.ToArray()
}

# ---------------------------------------------------------------- .ico (100 % a 300 %, y 256 para el Explorador)
$images = foreach ($n in 16, 20, 24, 32, 40, 48, 64, 256) {
    $bitmap = New-Icon $n
    [pscustomobject]@{ Size = $n; Data = $n -ge 256 ? (Get-Png $bitmap) : (Get-Dib $bitmap) }
    $bitmap.Dispose()
}
$file = [System.IO.MemoryStream]::new()
$w = [System.IO.BinaryWriter]::new($file)
$w.Write([uint16]0); $w.Write([uint16]1); $w.Write([uint16]$images.Count)
$offset = 6 + 16 * $images.Count
foreach ($i in $images) {
    $side = [byte]($i.Size % 256)
    $w.Write($side); $w.Write($side); $w.Write([byte]0); $w.Write([byte]0); $w.Write([uint16]1); $w.Write([uint16]32)
    $w.Write([uint32]$i.Data.Length); $w.Write([uint32]$offset)
    $offset += $i.Data.Length
}
foreach ($i in $images) { $w.Write([byte[]]$i.Data) }
[System.IO.File]::WriteAllBytes($icoPath, $file.ToArray())

# ---------------------------------------------------------------- PNG del MSIX
function Save-Asset([string]$name, [int]$canvas, [int]$size = $canvas) {
    $bitmap = New-Icon $canvas $size
    $bitmap.Save((Join-Path $assets "$name.png"), [System.Drawing.Imaging.ImageFormat]::Png)
    $bitmap.Dispose()
}
foreach ($scale in 100, 125, 150, 200, 400) {
    $k = $scale / 100
    Save-Asset "Square44x44Logo.scale-$scale" ([int][math]::Round(44 * $k)) ([int][math]::Round(36 * $k))
    Save-Asset "Square150x150Logo.scale-$scale" ([int][math]::Round(150 * $k)) ([int][math]::Round(80 * $k))
    Save-Asset "StoreLogo.scale-$scale" ([int][math]::Round(50 * $k))
}
foreach ($n in 16, 20, 24, 32, 40, 48, 256) {
    # "unplated" = sin fondo detrás: es el que usa la barra de tareas (tema oscuro y claro).
    foreach ($form in '', '_altform-unplated', '_altform-lightunplated') { Save-Asset "Square44x44Logo.targetsize-$n$form" $n }
}

Write-Host "Icono: $icoPath ($([math]::Round((Get-Item $icoPath).Length / 1KB)) KB); $((Get-ChildItem $assets -Filter *.png).Count) PNG en $assets"
