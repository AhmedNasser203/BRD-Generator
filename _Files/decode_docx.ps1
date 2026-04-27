param([string]$b64Path, [string]$outPath)
$b64 = Get-Content $b64Path -Raw
[IO.File]::WriteAllBytes($outPath, [Convert]::FromBase64String($b64))
Write-Output "wrote $outPath"
