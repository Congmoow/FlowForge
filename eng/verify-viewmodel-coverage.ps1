param(
    [Parameter(Mandatory = $true)]
    [string] $CoverageRoot,

    [double] $MinimumPercent = 93.08,

    [double] $MinimumCorePercent = 85.0,

    [int] $ExpectedReports = 0
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

function Add-CoverageSummary {
    param(
        [string] $Message
    )

    Write-Host $Message
    if ($env:GITHUB_STEP_SUMMARY) {
        Add-Content -LiteralPath $env:GITHUB_STEP_SUMMARY -Value $Message -Encoding utf8
    }
}

if (-not (Test-Path -LiteralPath $CoverageRoot -PathType Container)) {
    throw "覆盖率目录不存在：$CoverageRoot"
}

# VSTest 会把同一份报告再复制到 TRX 附件目录。按内容去重后再检查报告数量与行命中。
$seenReports = [System.Collections.Generic.HashSet[string]]::new([System.StringComparer]::Ordinal)
$coverageFiles = @(Get-ChildItem -LiteralPath $CoverageRoot -Recurse -Filter 'coverage.cobertura.xml' -File |
    Where-Object { $seenReports.Add((Get-FileHash -LiteralPath $_.FullName -Algorithm SHA256).Hash) })
if ($coverageFiles.Count -eq 0) {
    throw "未找到 Cobertura 报告：$CoverageRoot"
}
if ($ExpectedReports -gt 0 -and $coverageFiles.Count -ne $ExpectedReports) {
    throw "期望 $ExpectedReports 份覆盖率报告，实际找到 $($coverageFiles.Count) 份。"
}

$vmAllLines = [System.Collections.Generic.HashSet[string]]::new([System.StringComparer]::OrdinalIgnoreCase)
$vmCoveredLines = [System.Collections.Generic.HashSet[string]]::new([System.StringComparer]::OrdinalIgnoreCase)
$coreAllLines = [System.Collections.Generic.HashSet[string]]::new([System.StringComparer]::OrdinalIgnoreCase)
$coreCoveredLines = [System.Collections.Generic.HashSet[string]]::new([System.StringComparer]::OrdinalIgnoreCase)

foreach ($coverageFile in $coverageFiles) {
    $xml = [System.Xml.XmlDocument]::new()
    $xml.Load($coverageFile.FullName)

    foreach ($package in @($xml.SelectNodes('/coverage/packages/package'))) {
        $packageName = [string] $package.GetAttribute('name')
        foreach ($class in @($package.SelectNodes('./classes/class'))) {
            $fileName = ([string] $class.GetAttribute('filename')).Replace('\', '/')

            if ($fileName -match '(?i)(FlowForge\.App/ViewModels/.+)$') {
                $canonicalFile = $Matches[1]
                foreach ($line in @($class.SelectNodes('./lines/line'))) {
                    $key = '{0}:{1}' -f $canonicalFile, ([string] $line.GetAttribute('number'))
                    [void] $vmAllLines.Add($key)
                    if ([int] $line.GetAttribute('hits') -gt 0) {
                        [void] $vmCoveredLines.Add($key)
                    }
                }
            }

            if ($packageName -eq 'FlowForge.Core' -and $fileName -match '(?i)(FlowForge\.Core/.+)$') {
                $canonicalFile = $Matches[1]
                foreach ($line in @($class.SelectNodes('./lines/line'))) {
                    $key = '{0}:{1}' -f $canonicalFile, ([string] $line.GetAttribute('number'))
                    [void] $coreAllLines.Add($key)
                    if ([int] $line.GetAttribute('hits') -gt 0) {
                        [void] $coreCoveredLines.Add($key)
                    }
                }
            }
        }
    }
}

if ($vmAllLines.Count -eq 0) {
    throw 'Cobertura 报告中没有 FlowForge.App/ViewModels 行。'
}

if ($coreAllLines.Count -eq 0) {
    throw 'Cobertura 报告中没有 FlowForge.Core 行。'
}

$vmPercent = 100.0 * $vmCoveredLines.Count / $vmAllLines.Count
$corePercent = 100.0 * $coreCoveredLines.Count / $coreAllLines.Count

Add-CoverageSummary ('ViewModels 行覆盖率：{0:N2}%（{1}/{2}，{3} 个报告）' -f $vmPercent, $vmCoveredLines.Count, $vmAllLines.Count, $coverageFiles.Count)
Add-CoverageSummary ('FlowForge.Core 行覆盖率：{0:N2}%（{1}/{2}，{3} 个报告）' -f $corePercent, $coreCoveredLines.Count, $coreAllLines.Count, $coverageFiles.Count)

if ($vmPercent -lt $MinimumPercent) {
    throw ('ViewModels 行覆盖率 {0:N2}% 低于阈值 {1:N2}%。' -f $vmPercent, $MinimumPercent)
}

if ($corePercent -lt $MinimumCorePercent) {
    throw ('FlowForge.Core 行覆盖率 {0:N2}% 低于阈值 {1:N2}%。' -f $corePercent, $MinimumCorePercent)
}

Add-CoverageSummary ('覆盖率门禁通过：ViewModels ≥ {0:N2}%，Core ≥ {1:N2}%。' -f $MinimumPercent, $MinimumCorePercent)
