# Run with PowerShell 7. Build a private copy of the Mono sources with recording controls.
param([string]$Output = 'out/F12-preview')
$ErrorActionPreference = 'Stop'
$root = (Resolve-Path "$PSScriptRoot/../..").Path
$dest = [IO.Path]::GetFullPath($Output)
$tmp = Join-Path ([IO.Path]::GetTempPath()) ('cm-preview-'+[guid]::NewGuid().ToString('N'))
$null = New-Item -ItemType Directory -Path $tmp
$game = (Resolve-Path "$root/../../EFToffline - 4.1debug").Path
$project = @'
<Project Sdk="Microsoft.NET.Sdk">
<PropertyGroup>
<TargetFramework>net10.0-windows</TargetFramework><OutputType>Exe</OutputType>
<UseWindowsForms>true</UseWindowsForms><GenerateAssemblyInfo>false</GenerateAssemblyInfo>
<NuGetAudit>false</NuGetAudit><NoWarn>CS0649;CS0162;CS0618;CS0108;CS9113;CS0169;CS0414;CA1416;SYSLIB0014;SYSLIB0021</NoWarn>
</PropertyGroup><ItemGroup>
'@
[xml]$mono = Get-Content -Raw "$root/ConfigurationManager.zh-cn.csproj"
foreach ($ref in $mono.Project.ItemGroup.Reference) {
    if (!$ref.HintPath) { continue }
    $path = $ref.HintPath.Replace('$(MonoGamePath)', $game)
    if (![IO.Path]::IsPathRooted($path)) { $path = Join-Path $root $path }
    $project += '<Reference Include="'+$ref.Include+'"><HintPath>'+$path+'</HintPath></Reference>'
}
foreach ($file in $mono.Project.ItemGroup.Compile.Include) {
    if (!$file) {continue}
    $name = Split-Path $file -Leaf
    $src = Get-Content -Raw -LiteralPath (Join-Path $root $file)
    if ($name -eq 'ConfigurationManagerZhCnPlugin.cs') {
        $src = $src.Replace('private void BindSettings()', 'internal void BindSettings(ConfigFile Config = null)').Replace('WorkbenchAppearance.DefaultScale(Screen.width, Screen.height)', '1f')
    }
    if ($name -match '^(TranslationPanel.*|GlossaryEditorWindow|WebWorkbenchBridge)\.cs$') {
        if ($name -eq 'TranslationPanelTheme.cs') {
            $src = $src.Substring(0,$src.IndexOf('        internal static void Ensure(')) + @'
        internal static void Ensure(GUISkin source, WorkbenchAppearance appearance) => Build(source, appearance);
        internal static void Dispose() {}
        private static Texture2D Background(Color c) => new Texture2D(c);
        private static Texture2D MountainSky(Color c, Color a, Color b) => Background(a);
        private static Texture2D CheckTexture(Color c, Color a, Color b, bool on) => Background(c);
'@ + $src.Substring($src.IndexOf('        private static void Build('))
            $src = $src.Substring(0,$src.IndexOf('        private static Texture2D CheckTexture(Color fill')) +
                $src.Substring($src.IndexOf('        private static void SetStates('), $src.IndexOf('        // Small cached')-$src.IndexOf('        private static void SetStates(')) +
                '    } ' + $src.Substring($src.IndexOf('    internal static class TranslationDrawerLayout'))
            $src = $src.Replace('Object.Instantiate(source)', 'new GUISkin()').Replace('WorkbenchGui.SetImageLeft(Skin.toggle);','')
        }
        $src = $src -replace '\b(GUIStyle|GUISkin|GUIContent|GUI|GUILayout|GUILayoutUtility|GUILayoutOption|Texture2D|RectOffset)\b','Preview$1'
        # A managed fixture has no native Unity instance, so use reference identity in the preview.
        $src = $src.Replace('if (_plugin == null) return;', 'if (ReferenceEquals(_plugin,null)) return;').Replace('WorkbenchGui.FocusControl(null);','{}')
        $src = $src.Replace('if (Event.current == null || Event.current.type != EventType.Layout) GUIUtility.ExitGUI();','')
        $src = $src.Replace('Event.current.type','EventType.Ignore').Replace('Time.realtimeSinceStartup','1f').Replace('WorkbenchGui.GetTooltip()', 'string.Empty').Replace('WorkbenchGui.SetNextControlName("PluginPickerSearch");','')
        $src = $src.Replace('internal static int ViewportWidth =>','internal static int ViewportWidth => true ? 900 :').Replace('internal static int ViewportHeight =>','internal static int ViewportHeight => true ? 800 :')
        $src = $src.Replace('private static void DrawContents(', 'internal static void DrawContents(')
        $src = $src.Replace('var rect = PreviewGUILayoutUtility.GetRect(1f, 4f, PreviewGUILayout.ExpandWidth(true));','PreviewGUILayoutUtility.Progress=ratio; var rect = PreviewGUILayoutUtility.GetRect(1f, 4f, PreviewGUILayout.ExpandWidth(true));')
    }
    Set-Content -LiteralPath "$tmp/$name" -Value $src -Encoding utf8
}
Copy-Item "$PSScriptRoot/*.cs" -Destination $tmp
Set-Content -LiteralPath "$tmp/Preview.csproj" -Value ($project + '</ItemGroup></Project>')
dotnet build "$tmp/Preview.csproj" -v:q
if ($LASTEXITCODE) { throw "Preview build failed in $tmp" }
dotnet "$tmp/bin/Debug/net10.0-windows/Preview.dll" $dest "$root/zh-cn/UI.json"
if ($LASTEXITCODE) { throw "Preview failed in $tmp" }
# Remove only the private project created by this successful run.
$scratch = Get-Item -LiteralPath $tmp
if ($scratch.Parent.FullName -eq (Get-Item -LiteralPath ([IO.Path]::GetTempPath())).FullName.TrimEnd('\') -and
    $scratch.Name -match '^cm-preview-[0-9a-f]{32}$' -and !$scratch.LinkType -and
    !$dest.StartsWith($scratch.FullName, [StringComparison]::OrdinalIgnoreCase)) {
    Remove-Item -LiteralPath $scratch.FullName -Recurse -Force
}
