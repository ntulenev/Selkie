#requires -Version 7.3
[CmdletBinding()]
param([Parameter(Mandatory)][string]$Destination)

$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $true
$source = (Resolve-Path "$PSScriptRoot/../..").Path
if (Test-Path -LiteralPath $Destination) { throw 'Choose a new directory.' }
$directory = New-Item -ItemType Directory -Path $Destination
Push-Location -LiteralPath $directory.FullName
try {
    git init -b main
    dotnet new gitignore
    dotnet new sln -n CurrencyRatesMcp --format slnx
    dotnet new web -n CurrencyRatesMcp -o src/CurrencyRatesMcp -f net10.0 --no-restore
    dotnet new xunit -n CurrencyRatesMcp.Tests -o tests/CurrencyRatesMcp.Tests -f net10.0 --no-restore

    foreach ($name in '.editorconfig','LICENSE','NuGet.Config','Directory.Build.targets') {
        Copy-Item -LiteralPath (Join-Path $source $name) -Destination .
    }
    (Get-Content "$source/Directory.Build.props" -Raw) -replace '<Version>.*?</Version>', '<Version>0.1.0</Version>' |
        Set-Content Directory.Build.props
    $rules = New-Item -ItemType Directory -Path build/Selkie.Analyzers
    Get-ChildItem "$source/build/Selkie.Analyzers" -File |
        Where-Object Extension -in '.cs','.csproj','.md' | Copy-Item -Destination $rules.FullName
    $analyzer = Join-Path $rules.FullName ProjectRules.cs
    (Get-Content $analyzer -Raw).Replace('Selkie.App.Hosting.Composition','CurrencyRatesMcp.Hosting.Composition') |
        Set-Content $analyzer
    (Get-Content "$source/build/Verify-Rules.ps1" -Raw).Replace('src/Selkie.Models','src/CurrencyRatesMcp').
        Replace('tests/Selkie.Tests','tests/CurrencyRatesMcp.Tests') | Set-Content build/Verify-Rules.ps1

    @'
<Project>
  <PropertyGroup>
    <ManagePackageVersionsCentrally>true</ManagePackageVersionsCentrally>
  </PropertyGroup>
  <ItemGroup>
    <PackageVersion Include="ModelContextProtocol.AspNetCore" Version="2.5.0" />
    <PackageVersion Include="Microsoft.CodeAnalysis.CSharp" Version="5.0.0" />
    <PackageVersion Include="Microsoft.NET.Test.Sdk" Version="18.12.0" />
    <PackageVersion Include="xunit" Version="2.9.3" />
    <PackageVersion Include="xunit.runner.visualstudio" Version="3.1.5" />
  </ItemGroup>
</Project>
'@ | Set-Content Directory.Packages.props
    @'
<Project Sdk="Microsoft.NET.Sdk.Web">
  <ItemGroup>
    <PackageReference Include="ModelContextProtocol.AspNetCore" />
    <InternalsVisibleTo Include="CurrencyRatesMcp.Tests" />
  </ItemGroup>
</Project>
'@ | Set-Content src/CurrencyRatesMcp/CurrencyRatesMcp.csproj
    @'
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <IsTestProject>true</IsTestProject>
    <IsPackable>false</IsPackable>
  </PropertyGroup>
  <ItemGroup>
    <ProjectReference Include="../../src/CurrencyRatesMcp/CurrencyRatesMcp.csproj" />
    <PackageReference Include="Microsoft.NET.Test.Sdk" />
    <PackageReference Include="xunit" />
    <PackageReference Include="xunit.runner.visualstudio" />
    <Using Include="Xunit" />
  </ItemGroup>
</Project>
'@ | Set-Content tests/CurrencyRatesMcp.Tests/CurrencyRatesMcp.Tests.csproj
    dotnet sln add build/Selkie.Analyzers src/CurrencyRatesMcp tests/CurrencyRatesMcp.Tests
    dotnet test -m:1
    pwsh -NoProfile -File build/Verify-Rules.ps1
    git add -- .
    git commit -m 'Bootstrap a .NET 10 web project, xUnit and shared build rules'
    git switch -c feature/rate-domain
} finally {
    Pop-Location
}
