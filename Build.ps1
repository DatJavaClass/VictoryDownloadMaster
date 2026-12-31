<# File Name: Build | Creator: VDM | Associated Files: every project in src | Exposed Vars: None | Exposed Funcs: None | Desc: Makes the runnable VDM folder and the installer. Needs the .NET 10 SDK. #>
param([string]$Out = "$PSScriptRoot\Build")
$ErrorActionPreference = 'Stop'
$work = Join-Path ([IO.Path]::GetTempPath()) 'VDM-build'
$cargo = Join-Path $work 'cargo.zip'

function Run { & dotnet @args --nologo -v q; if ($LASTEXITCODE) { throw "dotnet $($args[0..1]) failed" } }

Run publish "$PSScriptRoot\src\VDM.App" -c Release -r win-x64 --self-contained '-p:PublishSingleFile=true' '-p:IncludeNativeLibrariesForSelfExtract=true' '-p:EnableCompressionInSingleFile=true' -o $Out
foreach ($name in 'Link', 'Repair') { Run build "$PSScriptRoot\src\VDM.$name" -c Release; Copy-Item "$work\bin\VDM.$name\release\VDM $name.exe" $Out } ## in: small helpers, out: beside VDM

Remove-Item "$Out\Chrome Extension" -Recurse -ErrorAction Ignore
Copy-Item "$PSScriptRoot\src\Extension" "$Out\Chrome Extension" -Recurse
Copy-Item "$PSScriptRoot\LICENSE" "$Out\LICENSE.txt"

Remove-Item $cargo -ErrorAction Ignore
Compress-Archive -Path "$Out\VDM.exe", "$Out\VDM Link.exe", "$Out\VDM Repair.exe", "$Out\Chrome Extension", "$Out\LICENSE.txt" -DestinationPath $cargo
Run build "$PSScriptRoot\src\VDM.Setup" -c Release "-p:Cargo=$cargo"
Copy-Item "$work\bin\VDM.Setup\release\VDM Setup.exe" $Out
