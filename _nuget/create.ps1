$ErrorActionPreference = "Stop"
$nugetDirectory = $PSScriptRoot
$repositoryRoot = Split-Path $nugetDirectory -Parent
$assemblyInfoPath = Join-Path $repositoryRoot "JobManGlobalAssemblyInfo.cs"
$outputDirectory = Join-Path $nugetDirectory "_output"
$assemblyInfoText = Get-Content -LiteralPath $assemblyInfoPath -Raw
if ($assemblyInfoText -notmatch 'VERSION\s*=\s*"([^"]+)"') {
	throw "JobManGlobalAssemblyInfo.cs icinde VERSION bulunamadi."
}
$jobManVersion = [Version]$Matches[1]
$packageVersion = $jobManVersion.ToString()
$directoryBuildPropsPath = Join-Path $repositoryRoot "Directory.Build.props"
$directoryBuildPropsText = Get-Content -LiteralPath $directoryBuildPropsPath -Raw
if ($directoryBuildPropsText -notmatch '<MicrosoftExtensionsVersion>([^<]+)</MicrosoftExtensionsVersion>') {
	throw "Directory.Build.props icinde MicrosoftExtensionsVersion bulunamadi."
}
$microsoftExtensionsVersion = $Matches[1]
if ($directoryBuildPropsText -notmatch '<MicrosoftBclCryptographyVersion>([^<]+)</MicrosoftBclCryptographyVersion>') {
	throw "Directory.Build.props icinde MicrosoftBclCryptographyVersion bulunamadi."
}
$microsoftBclCryptographyVersion = $Matches[1]
Write-Host "JobManVersion=$($jobManVersion) PackageVersion=$packageVersion MicrosoftExtensionsVersion=$microsoftExtensionsVersion MicrosoftBclCryptographyVersion=$microsoftBclCryptographyVersion"
dotnet build (Join-Path $repositoryRoot "JobMan.sln") -c Release --nologo
if ($LASTEXITCODE -ne 0) {
	throw "Release derlemesi basarisiz."
}
New-Item -ItemType Directory -Force -Path $outputDirectory | Out-Null
Get-ChildItem -LiteralPath $outputDirectory -Filter "*.nupkg" -ErrorAction SilentlyContinue | Remove-Item -Force
$nugetExe = Join-Path $nugetDirectory "nuget.exe"
$nuspecFiles = @(
	"JobMan.nuspec",
	"JobMan.Storage.PostgreSql.nuspec",
	"JobMan.Storage.SqlServer.nuspec"
)
foreach ($nuspecFile in $nuspecFiles) {
	& $nugetExe pack (Join-Path $nugetDirectory $nuspecFile) -Version $packageVersion -Properties "MicrosoftExtensionsVersion=$microsoftExtensionsVersion;MicrosoftBclCryptographyVersion=$microsoftBclCryptographyVersion" -OutputDirectory $outputDirectory
	if ($LASTEXITCODE -ne 0) {
		throw "Paketleme basarisiz: $nuspecFile"
	}
}
dotnet pack (Join-Path $repositoryRoot "Jobman.UI.AspNetCore\Jobman.UI.AspNetCore.ForNuget.csproj") -c Release -o $outputDirectory --nologo
if ($LASTEXITCODE -ne 0) {
	throw "Jobman.UI.AspNetCore paketlemesi basarisiz."
}
$verifyProject = Join-Path $nugetDirectory "VerifyJobManPackages\VerifyJobManPackages.csproj"
dotnet build $verifyProject -c Release --nologo
if ($LASTEXITCODE -ne 0) {
	throw "Surum dogrulama araci derlenemedi."
}
$verifyDll = Join-Path $nugetDirectory "VerifyJobManPackages\bin\Release\net10.0\VerifyJobManPackages.dll"
dotnet $verifyDll $outputDirectory $packageVersion
if ($LASTEXITCODE -ne 0) {
	throw "Paket surum dogrulamasi basarisiz."
}
Write-Host "Paketler hazir: $outputDirectory"
