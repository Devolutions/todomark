<#
Writes the C# class beside each English string table (editor/src/<project>/Resources/<Name>.resx): one static
property per key, read through a ResourceManager, so XAML can use {x:Static res:<Name>.Key} and a trimmed or Native AOT
build keeps every string. Run it after adding, renaming or removing a key in an English .resx. The translations
(<Name>.fr.resx, <Name>.de.resx) need no code; the tests check they have the same keys and placeholders.

    pwsh editor/scripts/Update-Strings.ps1               # every table
    pwsh editor/scripts/Update-Strings.ps1 -Name MainStrings
#>
param([string] $Name)

$ErrorActionPreference = 'Stop'
$src = Join-Path $PSScriptRoot '..' 'src'
$tables = Get-ChildItem $src -Recurse -Filter '*.resx' | Where-Object { $_.Directory.Name -eq 'Resources' -and $_.BaseName -notmatch '\.' }
if ($Name) { $tables = $tables | Where-Object BaseName -eq $Name }
if (-not $tables) { throw "No string table found$(if ($Name) { " named $Name" })" }

foreach ($table in $tables) {
    $project = Get-ChildItem $table.Directory.Parent.FullName -Filter '*.csproj' | Select-Object -First 1
    $root = ([xml](Get-Content $project.FullName -Raw)).Project.PropertyGroup.RootNamespace | Where-Object { $_ } | Select-Object -First 1
    $namespace = "$root.Resources"
    $keys = ([xml](Get-Content $table.FullName -Raw)).root.data | ForEach-Object { $_.name }
    $bad = $keys | Where-Object { $_ -notmatch '^[A-Za-z][A-Za-z0-9_]*$' }
    if ($bad) { throw "$($table.Name): keys must be C# names: $($bad -join ', ')" }
    $dupes = $keys | Group-Object | Where-Object Count -gt 1
    if ($dupes) { throw "$($table.Name): keys written twice: $($dupes.Name -join ', ')" }

    $lines = [System.Collections.Generic.List[string]]::new()
    $lines.Add('// Written by editor/scripts/Update-Strings.ps1 from ' + $table.Name + ': edit the .resx files and run it again.')
    $lines.Add("namespace $namespace;")
    $lines.Add('')
    $lines.Add('using System.Globalization;')
    $lines.Add('using System.Resources;')
    $lines.Add('')
    $lines.Add("public static class $($table.BaseName)")
    $lines.Add('{')
    $lines.Add("    private static readonly ResourceManager Manager = new(""$namespace.$($table.BaseName)"", typeof($($table.BaseName)).Assembly);")
    foreach ($key in $keys) {
        $lines.Add('')
        $lines.Add("    public static string $key => Get(""$key"");")
    }

    $lines.Add('')
    $lines.Add('    // The key itself when even English lacks it, so a missing string shows up instead of an empty label.')
    $lines.Add('    private static string Get(string key) => global::Devolutions.Todomark.TodoKeyText.Here(Manager.GetString(key, CultureInfo.CurrentUICulture) ?? key);')
    $lines.Add('}')
    $out = Join-Path $table.DirectoryName "$($table.BaseName).cs"
    [IO.File]::WriteAllText($out, ($lines -join "`r`n") + "`r`n", [Text.UTF8Encoding]::new($true))
    "$($table.BaseName): $($keys.Count) keys -> $out"
}
