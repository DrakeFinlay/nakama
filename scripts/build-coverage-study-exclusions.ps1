#requires -Version 7.0
param(
    [Parameter(Mandatory = $true)][string]$DictionaryZip
)
$ErrorActionPreference = 'Stop'
# Same pinned archive as CoverageReferenceStore; no personal data is read.
$expected = 'C25F1594482FCB55D02F66609584367A04136AF9E4CFAA15C207EB41500BC0D3'
if ((Get-FileHash -LiteralPath $DictionaryZip -Algorithm SHA256).Hash -ne $expected) {
    throw 'Dictionary archive does not match the pinned snapshot.'
}
Add-Type -AssemblyName System.IO.Compression.FileSystem
$archive = [System.IO.Compression.ZipFile]::OpenRead((Resolve-Path -LiteralPath $DictionaryZip))
try {
    $reader = [System.IO.StreamReader]::new($archive.GetEntry('jmdict-eng-3.6.2.json').Open())
    try { $dictionary = $reader.ReadToEnd() | ConvertFrom-Json -AsHashtable } finally { $reader.Dispose() }
} finally { $archive.Dispose() }
$exclusions = [ordered]@{}
foreach ($word in $dictionary.words) {
    $reason = $null
    if ($word.id -eq '1586730') { $reason = 'Curated exclusion: 粗/荒/アラ (fish remains, flaws, chaff)' }
    foreach ($sense in $word.sense) {
        if ($reason) { break }
        if ($sense.partOfSpeech -contains 'int') { $reason = 'Interjection' }
        elseif ($sense.misc -contains 'on-mim') { $reason = 'Onomatopoeia' }
        elseif ($sense.misc -contains 'uk') { $reason = 'Usually written in kana' }
    }
    if ($reason) { $exclusions[$word.id] = $reason }
}
$outputPath = Join-Path $PSScriptRoot '../src/AnkiStats.Core/coverage-study-exclusions.json'
[System.IO.File]::WriteAllText($outputPath, (($exclusions | ConvertTo-Json) -replace "`r`n", "`n") + "`n", [System.Text.UTF8Encoding]::new($false))
Write-Output "$($exclusions.Count) study exclusions written."
