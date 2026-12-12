param(
    [Parameter(Mandatory)][string]$LibraryPath,
    [Parameter(Mandatory)][string]$DalamudPath
)

$ErrorActionPreference = 'Stop'
$library = (Resolve-Path -LiteralPath $LibraryPath).Path
$dalamud = (Resolve-Path -LiteralPath $DalamudPath).Path
Add-Type -Path (Join-Path $dalamud 'Mono.Cecil.dll')

$resolver = [Mono.Cecil.DefaultAssemblyResolver]::new()
$resolver.AddSearchDirectory($dalamud)
$resolver.AddSearchDirectory((Split-Path -Parent $library))
$resolver.AddSearchDirectory([IO.Path]::GetDirectoryName([object].Assembly.Location))
$reader = [Mono.Cecil.ReaderParameters]::new()
$reader.AssemblyResolver = $resolver
$reader.InMemory = $true
$module = $null
$output = [IO.MemoryStream]::new()
try {
    $module = [Mono.Cecil.ModuleDefinition]::ReadModule($library, $reader)
    $font = $module.GetType('RebornMaterial.M3Fonts').Methods |
        Where-Object { $_.Name -eq 'GetFont' -and $_.Parameters.Count -eq 1 }
    $body = $module.GetType('RebornMaterial.M3').Methods |
        Where-Object { $_.Name -eq 'get_Body' -and $_.Parameters.Count -eq 0 }
    if ($null -eq $font -or $null -eq $body) {
        throw 'RebornMaterial font API changed.'
    }

    # Route Axis font requests to the same Dalamud font used for readable Korean body text.
    $font.Body.Instructions.Clear()
    $font.Body.Variables.Clear()
    $il = $font.Body.GetILProcessor()
    $il.Emit([Mono.Cecil.Cil.OpCodes]::Call, [Mono.Cecil.MethodReference]$body)
    $il.Emit([Mono.Cecil.Cil.OpCodes]::Ret)
    $module.Write($output)
    $module.Dispose()
    $module = $null
    [IO.File]::WriteAllBytes($library, $output.ToArray())
}
finally {
    if ($null -ne $module) {
        $module.Dispose()
    }
    $output.Dispose()
    $resolver.Dispose()
}
