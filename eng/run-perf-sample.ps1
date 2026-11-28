[CmdletBinding()]
param(
    [ValidateSet(100, 250, 500, 1000)]
    [int[]]$Nodes = @(1000),

    [int]$Seed = 20260803,

    [string]$Commit = "",

    [string]$OutputDirectory = "artifacts/perf",

    [string]$Cpu = "",

    [string]$Gpu = "",

    [string]$DotnetSdk = "",

    [switch]$CaptureScreenshot,

    [switch]$NoBuild,

    [switch]$DryRun
)

Set-StrictMode -Version Latest
$ErrorActionPreference = "Stop"

function Resolve-MetadataValue {
    param(
        [string]$ExplicitValue,
        [string]$EnvironmentVariableName,
        [scriptblock]$Detector
    )

    if (-not [string]::IsNullOrWhiteSpace($ExplicitValue)) {
        return $ExplicitValue.Trim()
    }

    $envValue = [Environment]::GetEnvironmentVariable($EnvironmentVariableName)
    if (-not [string]::IsNullOrWhiteSpace($envValue)) {
        return $envValue.Trim()
    }

    if ($null -ne $Detector) {
        try {
            $detected = & $Detector
            if (-not [string]::IsNullOrWhiteSpace($detected)) {
                return $detected.Trim()
            }
        }
        catch {
            Write-Verbose "自动探测 $EnvironmentVariableName 失败：$($_.Exception.Message)"
        }
    }

    return $null
}

function Get-DetectedCpu {
    if ($IsWindows -or $env:OS -eq "Windows_NT") {
        $names = @(
            Get-CimInstance -ClassName Win32_Processor |
                ForEach-Object { $_.Name } |
                Where-Object { -not [string]::IsNullOrWhiteSpace($_) } |
                ForEach-Object { $_.Trim() } |
                Select-Object -Unique
        )
        return ($names -join "; ")
    }

    if ($IsMacOS) {
        $brand = (& sysctl -n machdep.cpu.brand_string 2>$null)
        if ($LASTEXITCODE -eq 0) {
            return ($brand | Out-String).Trim()
        }
    }

    if ($IsLinux -and (Test-Path -LiteralPath "/proc/cpuinfo")) {
        $line = Select-String -LiteralPath "/proc/cpuinfo" -Pattern "^model name\s*:\s*(.+)$" | Select-Object -First 1
        if ($null -ne $line) {
            return $line.Matches[0].Groups[1].Value.Trim()
        }
    }

    return $null
}

function Get-DetectedGpu {
    if ($IsWindows -or $env:OS -eq "Windows_NT") {
        $names = @(
            Get-CimInstance -ClassName Win32_VideoController |
                ForEach-Object { $_.Name } |
                Where-Object { -not [string]::IsNullOrWhiteSpace($_) } |
                ForEach-Object { $_.Trim() } |
                Select-Object -Unique
        )
        return ($names -join "; ")
    }

    if ($IsMacOS) {
        $lines = @(& system_profiler SPDisplaysDataType 2>$null)
        if ($LASTEXITCODE -eq 0) {
            $models = @(
                $lines |
                    Select-String -Pattern "Chipset Model:\s*(.+)$" |
                    ForEach-Object { $_.Matches[0].Groups[1].Value.Trim() } |
                    Select-Object -Unique
            )
            return ($models -join "; ")
        }
    }

    if ($IsLinux -and (Get-Command lspci -ErrorAction SilentlyContinue)) {
        $lines = @(& lspci 2>$null)
        if ($LASTEXITCODE -eq 0) {
            $models = @(
                $lines |
                    Select-String -Pattern "(?:VGA compatible controller|3D controller|Display controller):\s*(.+)$" |
                    ForEach-Object { $_.Matches[0].Groups[1].Value.Trim() } |
                    Select-Object -Unique
            )
            return ($models -join "; ")
        }
    }

    return $null
}

$repoRoot = (Resolve-Path (Join-Path $PSScriptRoot "..")).Path

$resolvedCommit = Resolve-MetadataValue -ExplicitValue $Commit -EnvironmentVariableName "FLOWFORGE_PERF_COMMIT" -Detector {
    Push-Location $repoRoot
    try {
        $value = & git rev-parse --short HEAD 2>$null
        if ($LASTEXITCODE -eq 0) {
            return ($value | Out-String).Trim()
        }

        return $null
    }
    finally {
        Pop-Location
    }
}

$resolvedCpu = Resolve-MetadataValue -ExplicitValue $Cpu -EnvironmentVariableName "FLOWFORGE_PERF_CPU" -Detector { Get-DetectedCpu }
$resolvedGpu = Resolve-MetadataValue -ExplicitValue $Gpu -EnvironmentVariableName "FLOWFORGE_PERF_GPU" -Detector { Get-DetectedGpu }
$resolvedDotnetSdk = Resolve-MetadataValue -ExplicitValue $DotnetSdk -EnvironmentVariableName "DOTNET_SDK_VERSION" -Detector {
    $value = & dotnet --version 2>$null
    if ($LASTEXITCODE -eq 0) {
        return ($value | Out-String).Trim()
    }

    return $null
}

$missing = [System.Collections.Generic.List[string]]::new()
if ([string]::IsNullOrWhiteSpace($resolvedCommit)) { $missing.Add("FLOWFORGE_PERF_COMMIT / -Commit") }
if ([string]::IsNullOrWhiteSpace($resolvedCpu)) { $missing.Add("FLOWFORGE_PERF_CPU / -Cpu") }
if ([string]::IsNullOrWhiteSpace($resolvedGpu)) { $missing.Add("FLOWFORGE_PERF_GPU / -Gpu") }
if ([string]::IsNullOrWhiteSpace($resolvedDotnetSdk)) { $missing.Add("DOTNET_SDK_VERSION / -DotnetSdk") }

if ($missing.Count -gt 0) {
    throw "按 ADR-0006 规则，性能采样必须提供完整的环境与提交元数据；缺少：$($missing -join '、')。"
}

$resolvedOutputDir = if ([System.IO.Path]::IsPathRooted($OutputDirectory)) {
    [System.IO.Path]::GetFullPath($OutputDirectory)
}
else {
    [System.IO.Path]::GetFullPath((Join-Path $repoRoot $OutputDirectory))
}

$previousEnv = @{
    FLOWFORGE_PERF_COMMIT = [Environment]::GetEnvironmentVariable("FLOWFORGE_PERF_COMMIT")
    FLOWFORGE_PERF_CPU    = [Environment]::GetEnvironmentVariable("FLOWFORGE_PERF_CPU")
    FLOWFORGE_PERF_GPU    = [Environment]::GetEnvironmentVariable("FLOWFORGE_PERF_GPU")
    DOTNET_SDK_VERSION    = [Environment]::GetEnvironmentVariable("DOTNET_SDK_VERSION")
}

Push-Location $repoRoot
try {
    $env:FLOWFORGE_PERF_COMMIT = $resolvedCommit
    $env:FLOWFORGE_PERF_CPU = $resolvedCpu
    $env:FLOWFORGE_PERF_GPU = $resolvedGpu
    $env:DOTNET_SDK_VERSION = $resolvedDotnetSdk

    Write-Host "FLOWFORGE_PERF_COMMIT = $resolvedCommit"
    Write-Host "FLOWFORGE_PERF_CPU    = $resolvedCpu"
    Write-Host "FLOWFORGE_PERF_GPU    = $resolvedGpu"
    Write-Host "DOTNET_SDK_VERSION    = $resolvedDotnetSdk"

    if (-not $DryRun) {
        New-Item -ItemType Directory -Path $resolvedOutputDir -Force | Out-Null
        if (-not $NoBuild) {
            & dotnet build src/FlowForge.App/FlowForge.App.csproj --configuration Release
            if ($LASTEXITCODE -ne 0) {
                throw "Release 构建失败，无法启动性能采样。"
            }
        }
    }

    foreach ($nodeCount in $Nodes) {
        $jsonPath = Join-Path $resolvedOutputDir "fps-$nodeCount-$resolvedCommit.json"
        $arguments = @(
            "run",
            "--project", "src/FlowForge.App/FlowForge.App.csproj",
            "--configuration", "Release",
            "--no-build",
            "--",
            "--perf",
            "--nodes", "$nodeCount",
            "--seed", "$Seed",
            "--commit", $resolvedCommit,
            "--output", $jsonPath
        )

        if ($CaptureScreenshot) {
            $screenshotPath = Join-Path $resolvedOutputDir "flowforge-$nodeCount-$resolvedCommit.png"
            $arguments += @("--screenshot", $screenshotPath)
        }

        if ($DryRun) {
            Write-Host "dotnet $($arguments -join ' ')"
            continue
        }

        & dotnet @arguments
        if ($LASTEXITCODE -ne 0) {
            throw "节点数 $nodeCount 性能采样失败，退出码：$LASTEXITCODE"
        }

        Write-Output $jsonPath
    }
}
finally {
    foreach ($entry in $previousEnv.GetEnumerator()) {
        [Environment]::SetEnvironmentVariable($entry.Key, $entry.Value)
    }

    Pop-Location
}
