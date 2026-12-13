# Prints the "## [<version>] - <date>" section of CHANGELOG.md without its heading, for the release notes.
# Wrapped lines are joined: release notes show every line break, the changelog wraps at 120 characters.
# Fails when the changelog has no section for the version.
# Run locally: pwsh .github/scripts/changelog-section.ps1 0.9.3
param(
    [Parameter(Mandatory)] [string] $Version,
    [string] $Path = (Join-Path $PSScriptRoot '../../CHANGELOG.md')
)

$lines = Get-Content $Path -Encoding utf8
$start = [Array]::FindIndex($lines, [Predicate[string]] { param($l) $l -match "^## \[$([regex]::Escape($Version))\]" })
if ($start -lt 0) {
    Write-Error "CHANGELOG.md has no '## [$Version]' section: turn [Unreleased] into the version before releasing."
    exit 1
}

$end = $lines.Count
for ($i = $start + 1; $i -lt $lines.Count; $i++) {
    if ($lines[$i] -match '^## \[') {
        $end = $i
        break
    }
}

$out = [System.Collections.Generic.List[string]]::new()
foreach ($line in $lines[($start + 1)..($end - 1)]) {
    $text = $line.TrimEnd()
    $startsBlock = $text -eq '' -or $text -match '^(#|- |\* |\d+\. |\|)'
    if (-not $startsBlock -and $out.Count -gt 0 -and $out[$out.Count - 1] -ne '') {
        $out[$out.Count - 1] += ' ' + $text.Trim()
    }
    else {
        $out.Add($text)
    }
}

($out -join "`n").Trim()
