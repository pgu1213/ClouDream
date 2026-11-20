param([switch]$Apply)

$ErrorActionPreference = 'Stop'
$cleanupRoot = [System.IO.Path]::GetFullPath('D:\AI\Codex').TrimEnd('\')
$cleanupPrefix = $cleanupRoot + '\'
$planPath = 'D:\Dev\ClouDream\Docs\StorageCleanup_2026-11-17\cleanup_plan.json'
$cleanupPlan = Get-Content -Raw -LiteralPath $planPath | ConvertFrom-Json
$resolvedRoot = (Resolve-Path -LiteralPath $cleanupRoot).ProviderPath.TrimEnd('\')

# Refuse alternate roots and junctions before resolving any selected file.
if ($resolvedRoot -ne $cleanupRoot -or $cleanupPlan.root -ne 'D:\AI\Codex')
{
    throw 'Unexpected cleanup root.'
}
if ((Get-Item -LiteralPath $cleanupRoot).Attributes -band [System.IO.FileAttributes]::ReparsePoint)
{
    throw 'Cleanup root is a reparse point.'
}

$validated = [System.Collections.Generic.List[object]]::new()
foreach ($entry in $cleanupPlan.delete_files)
{
    # Only explicit existing files beneath the named output directory may be deleted.
    $candidate = [System.IO.Path]::GetFullPath([System.IO.Path]::Combine($cleanupRoot, $entry.path))
    if (-not $candidate.StartsWith($cleanupPrefix, [System.StringComparison]::OrdinalIgnoreCase))
    {
        throw "Target escapes cleanup root: $candidate"
    }
    $item = Get-Item -LiteralPath $candidate -Force
    if ($item.PSIsContainer -or $item.Length -ne $entry.bytes -or $item.LastWriteTimeUtc.Ticks -ne $entry.utc_ticks)
    {
        throw "Target changed since inventory: $candidate"
    }
    $ancestor = $item
    while ($ancestor.FullName -ne $cleanupRoot)
    {
        if ($ancestor.Attributes -band [System.IO.FileAttributes]::ReparsePoint)
        {
            throw "Reparse point in target path: $($ancestor.FullName)"
        }
        $ancestor = Get-Item -LiteralPath ([System.IO.Path]::GetDirectoryName($ancestor.FullName)) -Force
    }
    $validated.Add([pscustomobject]@{ Path = $candidate; Bytes = $item.Length; Reason = $entry.reason })
}

# Validate the complete selection before the first irreversible mutation.
Write-Output ([pscustomobject]@{ ValidatedFiles = $validated.Count; Bytes = $cleanupPlan.delete_bytes; Apply = $Apply.IsPresent } | ConvertTo-Json)
if (-not $Apply)
{
    return
}

$auditPath = 'D:\Dev\ClouDream\Docs\StorageCleanup_2026-11-17\deleted_files.jsonl'
foreach ($target in $validated)
{
    # Delete one validated file at a time. No recursive folder deletion or wildcard expansion is used.
    Remove-Item -LiteralPath $target.Path -Force
    $record = [pscustomobject]@{ Path = $target.Path; Bytes = $target.Bytes; Reason = $target.Reason; DeletedUtc = [DateTime]::UtcNow.ToString('o') }
    Add-Content -LiteralPath $auditPath -Value ($record | ConvertTo-Json -Compress) -Encoding utf8
}
Write-Output "Deleted $($validated.Count) explicitly validated intermediate files."
