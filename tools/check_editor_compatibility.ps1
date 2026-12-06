# Guard against publishing a build that loses the custom editor.
# Static metadata check only. Passing is necessary, not a substitute for runtime tests.
param([Parameter(Mandatory=$true)][string]$Folder)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Reflection.Metadata
$required = @{
 'PortIT.dll' = @{
  'PortIT.MainWindow' = @(
    'ActiveSlotLook','AddProjectAttire','AddProjectData','AskRemoveTarget','AskSlotRemoveDestination',
    'AttireTags','BuildSlotMeshRows','ChangeBuiltPreview','ChooseProjectRender','CloseExistingSvrmod',
    'DefaultRingIndex','DisplaySlotPreview','EnsureEntranceForEditAsync','HasEntranceModel','InitQuickRemove',
    'InitializeBuiltAttireViewer','InitializeImportedEditor','InitializeProjectAttires','InspectSlotEntrance',
    'InspectSlotRing','IsEntranceAttire','IsImportedRosterItem','IsRingAttire','LoadExistingSvrmod',
    'LoadExistingSvrmodWithoutWork','OpenSelectedBuilt3D','OutfitChanged','PacOfBuiltAttire','PickImportedRender',
    'PopulateBuiltAttireViewer','PopulateSlotLook','PutImportedInSourceList','QueueSlotPreview','RefreshSlotPreview',
    'RemoveFromLook','RemoveFromSlot','RemoveMaterial','RemoveSelectedMesh','ResetAdditionalAttiresForImport',
    'ResetBuiltAttireViewer','SaveExistingSvrmod','SetSlotActiveLook','ShowImportedInMainPreview',
    'SlotLeaveOut','SlotMeshChanged','SlotRequest','SlotUse','StopAutoPreview','get_ImportedDisplayName',
    'get_IsImportedProjectOpen','get_SelectedBuiltAttire','get_SelectedBuiltEntrance'
  )
 }
 'PortIT.Engine.dll' = @{
  'PortIT.Engine.Worker' = @(
    'CopyZipEntry','Entries','ManifestFields','ManifestLabel','ManifestUpdate','NormEntry',
    'OpenExistingSuperstar','PortProject','ReadEntryText','ReadNumeric','ReadSuperstar','SafeModId',
    'SaveExistingSuperstar','SaveRender','ShaOfEntry','ValidateAttirePac','WriteZipFile','WriteZipString'
  )
 }
}
$missing = [System.Collections.Generic.List[string]]::new()
$total = 0
foreach($file in $required.Keys) {
 $path = Join-Path $Folder $file
 if (!(Test-Path -LiteralPath $path -PathType Leaf)) { throw "Missing assembly: $path" }
 $stream = [System.IO.File]::OpenRead($path)
 $pe = [System.Reflection.PortableExecutable.PEReader]::new($stream)
 try {
  $md = [System.Reflection.Metadata.PEReaderExtensions]::GetMetadataReader($pe)
  $types = @{}
  foreach($handle in $md.TypeDefinitions) {
   $td = $md.GetTypeDefinition($handle)
   $name = $md.GetString($td.Namespace) + '.' + $md.GetString($td.Name)
   $methods = [System.Collections.Generic.HashSet[string]]::new([System.StringComparer]::Ordinal)
   foreach($mh in $td.GetMethods()) {
    $method = $md.GetMethodDefinition($mh)
    if($method.RelativeVirtualAddress -ne 0){ [void]$methods.Add($md.GetString($method.Name)) }
   }
   $types[$name] = $methods
  }
  foreach($type in $required[$file].Keys) {
   foreach($method in $required[$file][$type]) {
    $total++
    if (!$types.ContainsKey($type) -or !$types[$type].Contains($method)) { $missing.Add("${file} : ${type}::${method}") }
   }
  }
 } finally { $pe.Dispose(); $stream.Dispose() }
}
if($missing.Count -gt 0) {
 $missing | ForEach-Object { Write-Host "MISSING $_" }
 throw "RELEASE BLOCKED: $($missing.Count) of $total custom editor methods are missing. This build is NOT a replacement for V18.3."
}
Write-Host "Static compatibility gate passed ($total methods). Runtime UI, export and game tests are still mandatory."
