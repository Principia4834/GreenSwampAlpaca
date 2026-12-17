[CmdletBinding(SupportsShouldProcess = $true)]
param(
	[Parameter()]
	[string]$RootPath = $PSScriptRoot
)

$ErrorActionPreference = 'Stop'

if (-not (Test-Path -LiteralPath $RootPath -PathType Container)) {
	throw "Root directory does not exist: $RootPath"
}

$RootPath = [System.IO.Path]::GetFullPath($RootPath)
$supportedExtensions = @('.cs', '.js', '.razor')
$excludedDirectories = @('.git', 'bin', 'obj', 'tools')
$copyrightBody = @(
	'Copyright(C) 2025-2026 Andy Watson (andrew.w.watson@btinternet.com)'
	''
	'   This program is free software: you can redistribute it and/or modify'
	'   it under the terms of the GNU General Public License as published'
	'   by the Free Software Foundation, either version 3 of the License, or'
	'   (at your option) any later version.'
	''
	'   This program is distributed in the hope that it will be useful,'
	'   but WITHOUT ANY WARRANTY; without even the implied warranty of'
	'   MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE.  See the'
	'   GNU General Public License for more details.'
	''
	'   You should have received a copy of the GNU General Public License'
	'   along with this program.  If not, see <https://www.gnu.org/licenses/>.'
)

$files = @(
	Get-ChildItem -LiteralPath $RootPath -Recurse -File -Force |
		Where-Object {
			if ($supportedExtensions -notcontains $_.Extension.ToLowerInvariant()) {
				return $false
			}

			$relativePath = $_.FullName.Substring($RootPath.Length).TrimStart([char[]]@('\', '/'))
			$pathSegments = $relativePath -split '[\\/]'
			$normalizedRelativePath = $relativePath -replace '/', '\'
			$isBabylonLibrary = $normalizedRelativePath -match '(?i)(^|\\)lib\\babylon(\\|$)'
			return -not (@($pathSegments | Where-Object { $excludedDirectories -contains $_ }).Count -gt 0) -and -not $isBabylonLibrary
		} |
		Sort-Object -Property FullName
)

$copyrightHeaderPattern = '(?im)^\s*(?://|/\*|\*|<!--|@\*)?\s*Copyright\b'
$checkedCount = 0
$existingHeaderCount = 0
$missingHeaderCount = 0
$addedHeaderCount = 0

foreach ($file in $files) {
	$checkedCount++
	$reader = [System.IO.StreamReader]::new($file.FullName, [System.Text.Encoding]::UTF8, $true)
	try {
		$content = $reader.ReadToEnd()
		$encoding = $reader.CurrentEncoding
	}
	finally {
		$reader.Dispose()
	}

	$firstLines = ($content -split "`r`n|`n|`r" | Select-Object -First 20) -join "`n"
	if ($firstLines -match $copyrightHeaderPattern) {
		$existingHeaderCount++
		continue
	}

	$missingHeaderCount++
	Write-Output "Missing copyright header: $($file.FullName)"

	if (-not $PSCmdlet.ShouldProcess($file.FullName, 'Add copyright header')) {
		continue
	}

	$newlineMatch = [System.Text.RegularExpressions.Regex]::Match($content, "`r`n|`n|`r")
	$newline = if ($newlineMatch.Success) { $newlineMatch.Value } else { [Environment]::NewLine }
	$headerLines = @($copyrightBody)
	if ($file.Extension -ieq '.razor') {
		$headerLines[0] = "@* $($headerLines[0])"
		$headerLines += '*@'
	}
	else {
		$headerLines[0] = "/* $($headerLines[0])"
		$headerLines += '*/'
	}

	$header = $headerLines -join $newline
	$updatedContent = $header + $newline + $newline + $content
	[System.IO.File]::WriteAllText($file.FullName, $updatedContent, $encoding)
	$addedHeaderCount++
	Write-Output "Added copyright header: $($file.FullName)"
}

Write-Output "Checked: $checkedCount; already had a header: $existingHeaderCount; missing: $missingHeaderCount; added: $addedHeaderCount"