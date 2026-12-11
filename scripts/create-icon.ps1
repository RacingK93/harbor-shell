$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing
$taskRoot = Split-Path $PSScriptRoot -Parent
$taskAssets = Join-Path $taskRoot 'assets'
[System.IO.Directory]::CreateDirectory($taskAssets) | Out-Null
$taskImages = @()
foreach ($taskSize in @(16, 32, 48, 256)) {
    $taskBitmap = New-Object System.Drawing.Bitmap($taskSize, $taskSize)
    $taskGraphics = [System.Drawing.Graphics]::FromImage($taskBitmap)
    $taskGraphics.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
    $taskScale = $taskSize / 256.0
    $taskGraphics.ScaleTransform($taskScale, $taskScale)
    $taskShape = New-Object System.Drawing.Drawing2D.GraphicsPath
    $taskShape.AddArc(8, 8, 64, 64, 180, 90)
    $taskShape.AddArc(184, 8, 64, 64, 270, 90)
    $taskShape.AddArc(184, 184, 64, 64, 0, 90)
    $taskShape.AddArc(8, 184, 64, 64, 90, 90)
    $taskShape.CloseFigure()
    $taskBrush = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(59, 130, 246))
    $taskGraphics.FillPath($taskBrush, $taskShape)
    $taskPen = New-Object System.Drawing.Pen([System.Drawing.Color]::White, 17)
    $taskPen.StartCap = $taskPen.EndCap = [System.Drawing.Drawing2D.LineCap]::Round
    $taskGraphics.DrawLine($taskPen, 61, 84, 105, 125)
    $taskGraphics.DrawLine($taskPen, 105, 125, 61, 166)
    $taskGraphics.DrawLine($taskPen, 129, 167, 194, 167)
    $taskStream = New-Object System.IO.MemoryStream
    $taskBitmap.Save($taskStream, [System.Drawing.Imaging.ImageFormat]::Png)
    $taskImages += [PSCustomObject]@{ Size = $taskSize; Bytes = $taskStream.ToArray() }
    if ($taskSize -eq 256) { [System.IO.File]::WriteAllBytes((Join-Path $taskAssets 'icon.png'), $taskStream.ToArray()) }
    $taskStream.Dispose(); $taskPen.Dispose(); $taskBrush.Dispose(); $taskShape.Dispose(); $taskGraphics.Dispose(); $taskBitmap.Dispose()
}
$taskFile = [System.IO.File]::Create((Join-Path $taskAssets 'icon.ico'))
$taskWriter = New-Object System.IO.BinaryWriter($taskFile)
try {
    $taskWriter.Write([uint16]0); $taskWriter.Write([uint16]1); $taskWriter.Write([uint16]$taskImages.Count)
    $taskOffset = 6 + 16 * $taskImages.Count
    foreach ($taskImage in $taskImages) {
        $taskDimension = if ($taskImage.Size -eq 256) { 0 } else { $taskImage.Size }
        $taskWriter.Write([byte]$taskDimension); $taskWriter.Write([byte]$taskDimension)
        $taskWriter.Write([byte]0); $taskWriter.Write([byte]0); $taskWriter.Write([uint16]1); $taskWriter.Write([uint16]32)
        $taskWriter.Write([uint32]$taskImage.Bytes.Length); $taskWriter.Write([uint32]$taskOffset)
        $taskOffset += $taskImage.Bytes.Length
    }
    foreach ($taskImage in $taskImages) { $taskWriter.Write([byte[]]$taskImage.Bytes) }
} finally { $taskWriter.Dispose(); $taskFile.Dispose() }
