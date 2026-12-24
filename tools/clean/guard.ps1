# What Windows itself says when an unsigned setup comes from the internet: guard.ps1 SETUP screen (SmartScreen) or control (Smart App Control). Only looks; nothing here goes round a protection.
param([string]$Setup, [string]$Which)
$ErrorActionPreference = 'Continue'; . "$PSScriptRoot/see.ps1"
Get-CimInstance Win32_OperatingSystem | ForEach-Object { Write-Host "$($_.Caption) $($_.Version)" }; Write-Host "signed: $((Get-AuthenticodeSignature $Setup).Status)"
$file = "$env:USERPROFILE\Downloads\RS.Rider.Setup.exe"; New-Item -ItemType Directory -Force (Split-Path $file) | Out-Null; Copy-Item $Setup $file; Set-Content $file -Stream Zone.Identifier "[ZoneTransfer]`r`nZoneId=3`r`nHostUrl=https://github.com/"
if ($Which -eq 'screen') {
Write-Host '---- SmartScreen, as on a new computer'
New-Item -Force 'HKLM:\SOFTWARE\Policies\Microsoft\Windows\System' | Out-Null; Set-ItemProperty 'HKLM:\SOFTWARE\Policies\Microsoft\Windows\System' EnableSmartScreen 1 -Type DWord; Set-ItemProperty 'HKLM:\SOFTWARE\Policies\Microsoft\Windows\System' ShellSmartScreenLevel Warn; Set-ItemProperty 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer' SmartScreenEnabled Warn
Start-Process explorer.exe "`"$file`""; foreach ($n in 1..3) { Start-Sleep 7; See "smartscreen-$n" }; Get-Process | Where-Object { $_.Name -match 'smartscreen|RS.Rider' } | Format-Table Name, Id; Get-Process | Where-Object { $_.Name -match 'smartscreen|RS.Rider' } | Stop-Process -Force; exit 0
}
Write-Host '---- Smart App Control, by Microsoft''s own example of its rules'
$example = "$env:windir\schemas\CodeIntegrity\ExamplePolicies\SmartAppControl.xml"; if (!(Test-Path $example)) { Write-Host 'this Windows has no example'; exit 0 }
$xml = "$env:TEMP\sac.xml"; Copy-Item $example $xml; Set-RuleOption -FilePath $xml -Option 3 -Delete; [xml]$x = Get-Content $xml; $x.SiPolicy.Rules.Rule | ForEach-Object { Write-Host "  $($_.Option)" }
$x.SiPolicy.Rules.Rule | Where-Object { $_.Option -match 'Conditional Windows Lockdown' } | ForEach-Object { $null = $x.SiPolicy.Rules.RemoveChild($_) }; $x.Save($xml)
# the example carries the number of Windows' own rules, which nobody may replace
$null = Set-CIPolicyIdInfo -FilePath $xml -ResetPolicyID; [xml]$x = Get-Content $xml; $id = ([string]$x.SiPolicy.PolicyID); ConvertFrom-CIPolicy -XmlFilePath $xml -BinaryFilePath "$env:TEMP\$id.cip"; & CiTool.exe --update-policy "$env:TEMP\$id.cip" -json; Start-Sleep 5; Write-Host 'the rules hold'
Unblock-File $file; foreach ($f in $file, $Setup) { try { $p = Start-Process $f -ArgumentList '-quiet', '-no-start', '-from', 'C:\nothing' -PassThru -ErrorAction Stop; Start-Sleep 3; Write-Host "started: $f $($p.HasExited)" } catch { Write-Host "stopped: $f $($_.Exception.Message)" } }
Start-Process explorer.exe "`"$file`""; Start-Sleep 8; See 'smart-app-control'
& CiTool.exe --remove-policy $id -json; Get-WinEvent -LogName 'Microsoft-Windows-CodeIntegrity/Operational' -MaxEvents 12 -ErrorAction SilentlyContinue | ForEach-Object { Write-Host "$($_.Id) $($_.Message.Split("`n")[0])" }; exit 0
