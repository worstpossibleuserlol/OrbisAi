$ErrorActionPreference = "Stop"

$repoRoot = Resolve-Path (Join-Path $PSScriptRoot "..")
$imageSharp = Join-Path $repoRoot "third_party/OrbisGL/ImageSharp"
$source = Join-Path $imageSharp "src/ImageSharp/Memory/DiscontiguousBuffers/MemoryGroup{T}.cs"

if (-not (Test-Path $source)) {
    throw "Pinned OrbisGL ImageSharp source was not found: $source"
}

$revision = (& git -C $imageSharp rev-parse HEAD).Trim()
$expected = "0bd79e84e9c62093f1012a367e6acba767a692d7"
if ($revision -ne $expected) {
    throw "Unexpected ImageSharp revision $revision; expected $expected. Review this compatibility patch before use."
}

$content = [System.IO.File]::ReadAllText($source)
$old = "return MemoryMarshal.Cast<byte, T>(this.memoryGroupSpanCache.SingleArray).Slice(y * width, width);"
$new = "return MemoryMarshal.Cast<byte, T>(this.memoryGroupSpanCache.SingleArray.AsSpan()).Slice(y * width, width);"

if ($content.Contains($new)) {
    Write-Host "OrbisGL ImageSharp .NET 4.5 Span compatibility patch is already applied."
}
elseif ($content.Contains($old)) {
    $content = $content.Replace($old, $new)
    [System.IO.File]::WriteAllText($source, $content, [System.Text.UTF8Encoding]::new($false))
    Write-Host "Applied the narrow .NET 4.5 writable Span compatibility patch."
}
else {
    throw "Could not find the exact pinned ImageSharp line. Refusing to apply an unreviewed patch."
}
