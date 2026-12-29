[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)]
    [string]$ExecutablePath,

    [Parameter(Mandatory = $true)]
    [string]$WorkingDirectory
)

$ErrorActionPreference = 'Stop'
$executable = (Resolve-Path -LiteralPath $ExecutablePath).Path
$working = (Resolve-Path -LiteralPath $WorkingDirectory).Path
$profiles = @(Get-NetFirewallProfile -Profile Domain, Private, Public)
if ($profiles.Count -eq 0 -or @($profiles | Where-Object { -not $_.Enabled }).Count -gt 0) {
    throw 'Windows Defender Firewall must be enabled for the network-blocked smoke test.'
}

$ruleName = "C9-CommsClock-OfflineSmoke-$([Guid]::NewGuid().ToString('N'))"
$ruleCreated = $false
try {
    New-NetFirewallRule `
        -DisplayName $ruleName `
        -Description 'Temporary FR-22 test rule; blocks outbound network access for the packaged smoke process.' `
        -Direction Outbound `
        -Program $executable `
        -Action Block `
        -Profile Any | Out-Null
    $ruleCreated = $true

    $smokeProcess = Start-Process `
        -FilePath $executable `
        -ArgumentList @('--offline', '--smoke') `
        -WorkingDirectory $working `
        -NoNewWindow `
        -Wait `
        -PassThru
    $smokeExitCode = $smokeProcess.ExitCode
    $smokeProcess.Dispose()

    if ($smokeExitCode -ne 0) {
        throw "Packaged smoke exited with code $smokeExitCode while outbound traffic was blocked."
    }
}
finally {
    if ($ruleCreated) {
        Remove-NetFirewallRule -DisplayName $ruleName -ErrorAction Stop
    }
}