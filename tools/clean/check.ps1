# On a Windows machine that never saw the game: installs, starts, updates, mends and removes it as a player would. check.ps1 FIRST SECOND: the folders tools/release.sh calls "give",
# the second with a newer version in it. -Drawer DIR holds a graphics driver that works without a card (Mesa's lavapipe), for a machine that has none.
param([string]$First, [string]$Second, [string]$Drawer)
$ErrorActionPreference = 'Stop'; . "$PSScriptRoot/see.ps1"
$setup = "$First\RS Rider Setup.exe"; $home_ = "$env:LOCALAPPDATA\Programs\RS Rider"; $starter = "$home_\RS Rider.exe"; $saves = "$env:LOCALAPPDATA\RS Rider"; $log = "$saves\Log\setup.log"
$key = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\RS Rider'; $links = "$([Environment]::GetFolderPath('DesktopDirectory'))\RS Rider.lnk", "$([Environment]::GetFolderPath('Programs'))\RS Rider.lnk"
function Run([string]$file, [string[]]$with, [int]$seconds = 900) { $p = Start-Process $file -ArgumentList $with -PassThru; $null = $p.Handle; if (!$p.WaitForExit($seconds * 1000)) { See 'stuck'; $p.Kill(); return 'stuck' }; $p.ExitCode }
function Newest { (Get-Content "$home_\game\version.txt").Split(' ')[0] }
function Damage { Get-ChildItem "$home_\game" -Recurse -File | Measure-Object Length -Sum | ForEach-Object { "$($_.Count) files, $([Math]::Round($_.Sum / 1e6)) MB" } }

# somebody who had an unpacked copy before: their rides and their backups must be the same bytes at the end
$mine = @{ "$saves\Rides\old.fit" = 'an old ride'; "$env:USERPROFILE\Saved Games\RS Rider\one.rider" = 'a backup' }
foreach ($f in $mine.Keys) { New-Item -ItemType Directory -Force (Split-Path $f) | Out-Null; [IO.File]::WriteAllText($f, $mine[$f]) }

Write-Host '---- installing, with its windows'
$clock = [Diagnostics.Stopwatch]::StartNew(); $p = Start-Process $setup -ArgumentList '-from', "`"$First`"" -PassThru
Must (Until 60 { [Windows]::All() -contains 'RS Rider' }) 'the setup shows its window'; Start-Sleep 2; See 'asks'; $clock.Restart(); $null = [Windows]::Press('RS Rider', 100)
Start-Sleep 4; See 'fetches'; $busy = Until 900 { $p.HasExited -or (Test-Path "$home_\RS-Rider.list") }; Start-Sleep 3; See 'ready'; Must (Test-Path $starter) 'it is installed'; Write-Host "installed after $([Math]::Round($clock.Elapsed.TotalSeconds)) s: $(Damage)"
$null = [Windows]::Press('RS Rider', 2); Must (Until 20 { $p.HasExited }) 'the setup ends'; Get-Content $log
$shell = New-Object -ComObject WScript.Shell; foreach ($l in $links) { Must ((Test-Path $l) -and $shell.CreateShortcut($l).TargetPath -eq $starter) "a shortcut at $l" }
Must ((Get-ItemProperty $key).DisplayName -eq 'RS Rider') 'Windows lists it among the programs'; Must ((Get-Item 'HKCU:\Software\Classes\RSRider.Character\shell\open\command').GetValue('') -eq "`"$starter`" `"%1`"") 'a .rider file opens with it'
Must (!(Get-ChildItem $home_ -Recurse -File | Where-Object { Get-Item $_.FullName -Stream Zone.Identifier -ErrorAction SilentlyContinue })) 'no file is marked as coming from the internet'
Must ((Run $starter '-repair', '-quiet') -eq 0) 'every file is what was packed'

Write-Host '---- the game itself'
$rider = "$home_\game\Rider.exe"; $out = "$env:TEMP\extras.txt"; $q = Start-Process $rider -ArgumentList 'extras' -RedirectStandardOutput $out -RedirectStandardError "$out.err" -PassThru; $null = $q.WaitForExit(60000); Get-Content $out, "$out.err"; Must ((Get-Content $out -Raw) -match 'extras') 'the game runs without anything installed'
$q = Start-Process $rider -ArgumentList 'try', '-world', 'gielinor' -RedirectStandardOutput $out -RedirectStandardError "$out.err" -PassThru; $null = $q.Handle; $null = $q.WaitForExit(240000); Get-Content $out, "$out.err" | Select-Object -Last 12
Write-Host 'without a graphics card'; $q = Start-Process $starter -ArgumentList '-silent' -PassThru; $null = Until 40 { [Windows]::All() -contains 'RS Rider' }; Start-Sleep 5; See 'no-card'; $null = [Windows]::Close('RS Rider'); Start-Sleep 3; Get-Process Rider, 'RS Rider' -ErrorAction SilentlyContinue | Stop-Process -Force
if ($Drawer) {
  # in the registry, since Vulkan ignores the variables for whoever is an administrator, as everybody is on GitHub's machine
  $driver = (Get-ChildItem $Drawer -Recurse -Filter lvp_icd*.json | Where-Object FullName -match 'x64' | Select-Object -First 1).FullName; New-Item -Force 'HKLM:\SOFTWARE\Khronos\Vulkan\Drivers' | Out-Null; New-ItemProperty 'HKLM:\SOFTWARE\Khronos\Vulkan\Drivers' -Name $driver -Value 0 -PropertyType DWord -Force | Out-Null; Write-Host "drawn by $driver"
  # which of its cleverer ways this driver can't take, if any
  $way = $null; foreach ($try in @(), @('-no-rays'), @('-no-mesh'), @('-no-rays', '-no-mesh')) {
    $q = Start-Process $rider -ArgumentList (@('-silent', '-window', '-drawn', '0.3') + $try) -WorkingDirectory $home_ -RedirectStandardOutput $out -RedirectStandardError "$out.err" -PassThru; $null = $q.Handle
    if ($q.WaitForExit(45000)) { Write-Host "with '$try' it ended with $($q.ExitCode) after $([Math]::Round(($q.ExitTime - $q.StartTime).TotalSeconds)) s"; Get-Content $out, "$out.err" -Tail 12; Get-WinEvent -FilterHashtable @{ LogName = 'Application'; StartTime = $q.StartTime } -ErrorAction SilentlyContinue | Select-Object -First 3 | ForEach-Object { Write-Host $_.Message } }
    else { See "way$($try -join '')"; $q.Kill(); $way = $try; Write-Host "with '$try' it stays"; break }
  }
  $q = Start-Process $starter -ArgumentList (@('-silent', '-window', '-drawn', '0.3') + $way) -PassThru; foreach ($n in 1..3) { Start-Sleep 25; See "game-$n" }
  # with the city in it this stand-in for a card falls over in code it made itself (Mesa, 24 December 2026): it reads a binding though none of its eight lanes is switched on, from address 8. No real card works that way
  $stays = [bool](Get-Process Rider -ErrorAction SilentlyContinue); if (Test-Path "$home_\game\World") { Write-Host "with the city, on a made-up card, it stays: $stays (not counted)" } else { Must $stays 'the game stays open' }; Must (!(Select-String -Path "$saves\Log\game.log" -Pattern 'ERROR' -Quiet)) 'and has nothing to complain about'; Start-Process $starter -ArgumentList '-silent', '-window'; Start-Sleep 8; See 'twice'
  Get-Process Rider, 'RS Rider' -ErrorAction SilentlyContinue | Stop-Process -Force; Get-ChildItem "$saves\Log" | ForEach-Object { Write-Host "== $($_.Name)"; Get-Content $_.FullName -Tail 25 }
}

Write-Host '---- a newer version'
# what the game itself wrote counts from here on, too
Start-Sleep 2; $all = Get-ChildItem $saves -Recurse -File | Where-Object FullName -notlike '*\Log\*' | Get-FileHash; Write-Host "$(@($all).Count) files of the player: $(($all.Path | Split-Path -Leaf) -join ', ')"
Start-Sleep 2; $was = Newest; [IO.File]::WriteAllText("$home_\source.txt", $Second); Must ((Run $starter '-quiet', '-no-start') -eq 0) 'the starter fetches it by itself'; Write-Host "$was, then $(Newest)"; Must ((Newest) -ne $was) 'the newer version is in place'; Must ((Get-ItemProperty $key).DisplayVersion -eq (Newest)) 'and Windows lists it'
Start-Sleep 1; Must ((Run $starter '-quiet', '-no-start') -eq 0) 'it starts again'; Get-Content "$home_\update.txt"; Must (!(Test-Path "$starter.old")) 'nothing of the old starter stays'
Write-Host '---- damage'
$hurt = Get-ChildItem "$home_\game" -Recurse -Filter *.pack | Select-Object -First 1; [IO.File]::WriteAllText($hurt.FullName, 'broken'); Remove-Item "$home_\game\Rider.dll"; Must ((Run $starter '-quiet', '-no-start') -eq 0 -and (Test-Path "$home_\game\Rider.dll")) 'a missing file comes back by itself'; Must ((Run $starter '-repair', '-quiet') -eq 0) 'it mends itself'; Must ((Get-Item $hurt.FullName).Length -gt 6) 'the broken file is whole again'
Write-Host '---- the scanner'
$scan = Get-ChildItem "$env:ProgramData\Microsoft\Windows Defender\Platform\*\MpCmdRun.exe", "$env:ProgramFiles\Windows Defender\MpCmdRun.exe" -ErrorAction SilentlyContinue | Select-Object -Last 1; if ($scan) { & $scan.FullName -SignatureUpdate | Select-Object -Last 2; foreach ($f in $setup, $home_) { & $scan.FullName -Scan -ScanType 3 -File $f -DisableRemediation | Select-Object -Last 3; Write-Host "scanner on ${f}: $LASTEXITCODE" } }; $global:LASTEXITCODE = 0
Write-Host '---- removing'
$p = Start-Process $starter -ArgumentList '-remove' -PassThru; Start-Sleep 3; See 'remove'; $null = [Windows]::Press('RS Rider', 2); $null = $p.WaitForExit(10000); Must (Test-Path $starter) 'Cancel keeps it'
$null = Run $starter '-remove', '-quiet'; Must (Until 60 { !(Test-Path $home_) }) 'its folder is gone'; if (Test-Path $home_) { Get-ChildItem $home_ -Recurse | Select-Object -First 10 FullName }
Must (!(Test-Path $key) -and !(Test-Path $links[0]) -and !(Test-Path $links[1]) -and !(Test-Path 'HKCU:\Software\Classes\.rider')) 'Windows forgot it'
foreach ($f in $mine.Keys) { Must ([IO.File]::ReadAllText($f) -eq $mine[$f]) "untouched: $f" }; foreach ($f in $all) { Must ((Get-FileHash $f.Path).Hash -eq $f.Hash) "untouched: $($f.Path)" }
Get-Content $log; Write-Host "$script:wrong wrong"; exit [Math]::Min($script:wrong, 1)
