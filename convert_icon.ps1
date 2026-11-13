Add-Type -AssemblyName System.Drawing
$icoPath = "C:\Users\Iwamoto\.gemini\antigravity\scratch\AudioQuickWidget\app_icon.ico"
$pngPath = "C:\Users\Iwamoto\.gemini\antigravity\scratch\AudioQuickWidget\app_icon.png"
$fileStream = [System.IO.File]::OpenRead($icoPath)
$icon = New-Object System.Drawing.Icon($fileStream, 256, 256)
$bmp = $icon.ToBitmap()
$bmp.Save($pngPath, [System.Drawing.Imaging.ImageFormat]::Png)
$bmp.Dispose()
$icon.Dispose()
$fileStream.Close()
Write-Host "Done"
