# On a clean Windows machine: what is public now is installed from its page, then finds a newer version by itself, as a player's copy does. update.ps1 NEWER: the folder tools/release.sh calls "give",
# made with the public list as OLD.list, so it holds only what changed.
param([Parameter(Mandatory)][string]$Newer)
$ErrorActionPreference = 'Stop'; $home_ = "$env:LOCALAPPDATA\Programs\RS Rider"; $starter = "$home_\RS Rider.exe"; $saves = "$env:LOCALAPPDATA\RS Rider"; $log = "$saves\Log\setup.log"; $wrong = 0
function Must([bool]$so, [string]$what) { if ($so) { "right  $what" } else { "WRONG  $what"; $script:wrong++ } }
function Run($file, [string[]]$with) { $p = Start-Process $file -ArgumentList $with -PassThru -Wait; Must ($p.ExitCode -eq 0) "$with" }
Invoke-WebRequest "https://github.com/$env:GITHUB_REPOSITORY/releases/latest/download/RS.Rider.Setup.exe" -OutFile 'RS Rider Setup.exe'
New-Item -ItemType Directory -Force "$saves\Rides" | Out-Null; [IO.File]::WriteAllText("$saves\Rides\old.fit", 'a ride'); Copy-Item "$PSScriptRoot\rider.save" "$saves\rider.save"        # somebody who has been about for a while (made up)
function Kept { (Get-FileHash "$saves\rider.save").Hash -eq (Get-FileHash "$PSScriptRoot\rider.save").Hash -and [IO.File]::ReadAllText("$saves\Rides\old.fit") -eq 'a ride' }
Run '.\RS Rider Setup.exe' '-quiet', '-no-start'; $was = Get-Content "$home_\game\version.txt"
$rider = "$home_\game\Rider.exe"; $q = Start-Process $rider -ArgumentList 'extras' -PassThru -Wait; Must ($q.ExitCode -eq 0) "the public version runs: $was"
[IO.File]::WriteAllText("$home_\source.txt", $Newer); Run $starter '-quiet', '-no-start'; $now = Get-Content "$home_\game\version.txt"
Must ($now -ne $was) "it became $now"
function Listed { (Get-ItemProperty 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\RS Rider').DisplayVersion }
# the starter of 2026.12.24 can't tell Windows itself, the new one does at its first start
Run $starter '-quiet', '-no-start'; Must ((Listed) -eq $now.Split(' ')[0]) 'Windows lists it'; $q = Start-Process $rider -ArgumentList 'extras' -PassThru -Wait; Must ($q.ExitCode -eq 0) 'the newer version runs'
# and one more, in which the new starter replaces itself while the game was played: the same files, a starter one byte longer
robocopy $home_ "$pwd\next" /E /XF RS-Rider.list source.txt *.old /NFL /NDL /NJH /NJS | Out-Null; $s = [IO.File]::Open("$pwd\next\RS Rider.exe", 'Append'); $s.WriteByte(0); $s.Dispose()
dotnet run -c Release --project Fetch/Pack -- "$pwd\next" "$pwd\next give" -version 9999.1.2 -before "$Newer\RS-Rider.list" | Out-Host
[IO.File]::WriteAllText("$home_\source.txt", "$pwd\next give"); Run $starter '-quiet', 'extras'; Must ((Listed) -eq '9999.1.2') 'after the next one Windows lists it at once'; Must ((Get-Item $starter).Length -eq (Get-Item "$pwd\next\RS Rider.exe").Length) 'the starter was replaced'
Must (@(Select-String -Path $log -Pattern 'Not yet in place').Count -le 1) 'only the public starter stumbled'
# every file is what the newer list says, looked at byte by byte; what an update didn't touch comes from the public page if it is hurt
Run $starter '-repair', '-quiet'; Must (Kept) 'the rider and the rides are untouched'
# somebody new, on a computer without the game: the new setup, with the parcels of the version before beside its own, as they lie on the page
Run $starter '-remove', '-quiet'; for ($i = 0; $i -lt 60 -and (Test-Path $home_); $i++) { Start-Sleep 1 }; Must (!(Test-Path $home_)) 'it is gone'; Must (Kept) 'the rider and the rides are still there'
foreach ($parcel in (gh release view --repo $env:GITHUB_REPOSITORY --json assets --jq '.assets[].name' | Where-Object { $_ -like 'parts-*' })) { gh release download --repo $env:GITHUB_REPOSITORY --pattern $parcel --dir $Newer }
Run "$Newer\RS Rider Setup.exe" '-quiet', '-no-start'; Must ((Get-Content "$home_\game\version.txt") -eq $now) "installed afresh: $now"; Must ((Listed) -eq $now.Split(' ')[0]) 'Windows lists it'
$q = Start-Process $rider -ArgumentList 'extras' -PassThru -Wait; Must ($q.ExitCode -eq 0) 'it runs'; Run "$home_\RS Rider.exe" '-repair', '-quiet'
Get-Content $log; "$wrong wrong, $was to $now"; exit [Math]::Min($wrong, 1)
