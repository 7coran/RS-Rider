# On a clean Windows machine: what is public now is installed from its page, then finds a newer version by itself, as a player's copy does. update.ps1 NEWER: the folder tools/release.sh calls "give",
# made with the public list as OLD.list, so it holds only what changed.
param([Parameter(Mandatory)][string]$Newer)
$ErrorActionPreference = 'Stop'; $home_ = "$env:LOCALAPPDATA\Programs\RS Rider"; $starter = "$home_\RS Rider.exe"; $saves = "$env:LOCALAPPDATA\RS Rider"; $log = "$saves\Log\setup.log"; $wrong = 0
function Must([bool]$so, [string]$what) { if ($so) { "right  $what" } else { "WRONG  $what"; $script:wrong++ } }
function Run($file, [string[]]$with) { $p = Start-Process $file -ArgumentList $with -PassThru -Wait; Must ($p.ExitCode -eq 0) "$with" }
Invoke-WebRequest "https://github.com/$env:GITHUB_REPOSITORY/releases/latest/download/RS.Rider.Setup.exe" -OutFile 'RS Rider Setup.exe'
New-Item -ItemType Directory -Force "$saves\Rides" | Out-Null; [IO.File]::WriteAllText("$saves\Rides\old.fit", 'a ride')
Run '.\RS Rider Setup.exe' '-quiet', '-no-start'; $was = Get-Content "$home_\game\version.txt"
# a rider made by the public version
$rider = "$home_\game\Rider.exe"; $q = Start-Process $rider -ArgumentList 'extras' -PassThru -Wait; Must ($q.ExitCode -eq 0) "the public version runs: $was"
[IO.File]::WriteAllText("$home_\source.txt", $Newer); Run $starter '-quiet', '-no-start'; $now = Get-Content "$home_\game\version.txt"
Must ($now -ne $was) "it became $now"; Must ((Get-ItemProperty 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\RS Rider').DisplayVersion -eq $now.Split(' ')[0]) 'Windows lists it'
Run $starter '-quiet', '-no-start'; $q = Start-Process $rider -ArgumentList 'extras' -PassThru -Wait; Must ($q.ExitCode -eq 0) 'the newer version runs'
# every file is what the newer list says, looked at byte by byte; what an update didn't touch comes from the public page if it is hurt
Run $starter '-repair', '-quiet'; Must ([IO.File]::ReadAllText("$saves\Rides\old.fit") -eq 'a ride') 'the rides are untouched'
Get-Content $log; "$wrong wrong"; exit [Math]::Min($wrong, 1)
