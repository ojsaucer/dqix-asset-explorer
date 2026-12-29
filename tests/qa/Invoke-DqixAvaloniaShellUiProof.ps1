param(
  [string]$Dll = "",
  [string]$Workspace = "",
  [string]$OutDir = "",
  [string]$Dotnet = ""
)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName UIAutomationClient,UIAutomationTypes,System.Drawing
Add-Type @"
using System; using System.Runtime.InteropServices; using System.Threading;
public class DqixUi {
  [DllImport("user32.dll")] public static extern bool SetProcessDpiAwarenessContext(IntPtr v);
  [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h);
  [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr h,int n);
  [DllImport("user32.dll")] public static extern bool BringWindowToTop(IntPtr h);
  [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
  [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
  [DllImport("kernel32.dll")] public static extern uint GetCurrentThreadId();
  [DllImport("user32.dll")] public static extern bool AttachThreadInput(uint a,uint b,bool c);
  [DllImport("user32.dll")] public static extern bool SetCursorPos(int x,int y);
  [DllImport("user32.dll")] public static extern void keybd_event(byte vk,byte scan,uint flags,UIntPtr extra);
  [DllImport("user32.dll")] public static extern uint SendInput(uint n, INPUT[] inputs, int size);
  [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h, out RECT r);
  [DllImport("user32.dll")] public static extern bool PrintWindow(IntPtr h, IntPtr hdc, uint flags);
  [DllImport("user32.dll")] public static extern IntPtr SendMessage(IntPtr h,uint msg,IntPtr w,IntPtr l);
  [DllImport("user32.dll")] public static extern uint GetDpiForWindow(IntPtr h);
  [DllImport("user32.dll")] public static extern int GetSystemMetrics(int n);
  [DllImport("user32.dll", CharSet=CharSet.Unicode)] public static extern IntPtr FindWindow(string cls,string title);
  [DllImport("user32.dll")] public static extern void mouse_event(uint f,int dx,int dy,uint data,UIntPtr extra);
  [StructLayout(LayoutKind.Sequential)] public struct RECT { public int Left,Top,Right,Bottom; }
  [StructLayout(LayoutKind.Sequential)] public struct MOUSEINPUT { public int dx,dy; public uint mouseData,dwFlags,time; public UIntPtr extra; }
  [StructLayout(LayoutKind.Sequential)] public struct KEYBDINPUT { public ushort wVk,wScan; public uint dwFlags,time; public UIntPtr extra; }
  [StructLayout(LayoutKind.Explicit)] public struct IU { [FieldOffset(0)] public MOUSEINPUT mi; [FieldOffset(0)] public KEYBDINPUT ki; }
  [StructLayout(LayoutKind.Sequential)] public struct INPUT { public uint type; public IU u; }
  static uint Send(INPUT[] a){ return SendInput((uint)a.Length,a,Marshal.SizeOf(typeof(INPUT))); }
  public static uint Click(int x,int y){ SetCursorPos(x,y); Thread.Sleep(90);
    var a=new INPUT[2]; a[0].type=0; a[0].u.mi.dwFlags=2; a[1].type=0; a[1].u.mi.dwFlags=4; return Send(a); }
  public static void Hover(int x,int y){ SetCursorPos(x,y); }
  public static void Key(byte vk){ keybd_event(vk,0,0,UIntPtr.Zero); Thread.Sleep(40); keybd_event(vk,0,2,UIntPtr.Zero); }
  public static void Ctrl(byte vk){ keybd_event(0x11,0,0,UIntPtr.Zero); Thread.Sleep(30); keybd_event(vk,0,0,UIntPtr.Zero); Thread.Sleep(30); keybd_event(vk,0,2,UIntPtr.Zero); Thread.Sleep(30); keybd_event(0x11,0,2,UIntPtr.Zero); }
  public static void ShiftTab(){ keybd_event(0x10,0,0,UIntPtr.Zero); Thread.Sleep(30); keybd_event(0x09,0,0,UIntPtr.Zero); Thread.Sleep(30); keybd_event(0x09,0,2,UIntPtr.Zero); Thread.Sleep(30); keybd_event(0x10,0,2,UIntPtr.Zero); }
  static INPUT K(ushort vk, bool up){ var i=new INPUT(); i.type=1; i.u.ki.wVk=vk; i.u.ki.dwFlags= up ? 2u : 0u; return i; }
  public static uint ReplaceText(string s){
    var ev=new System.Collections.Generic.List<INPUT>();
    ev.Add(K(0x11,false)); ev.Add(K(0x41,false)); ev.Add(K(0x41,true)); ev.Add(K(0x11,true));
    ev.Add(K(0x08,false)); ev.Add(K(0x08,true));
    foreach(char ch in s){ byte vk=(ch>='a'&&ch<='z')?(byte)(ch-32):(byte)ch; ev.Add(K(vk,false)); ev.Add(K(vk,true)); }
    return SendInput((uint)ev.Count, ev.ToArray(), Marshal.SizeOf(typeof(INPUT)));
  }
  public static bool IsForeground(IntPtr h){ return GetForegroundWindow()==h; }
  public static bool Focus(IntPtr h){ ShowWindow(h,9); BringWindowToTop(h);
    uint fpid; uint fg=GetWindowThreadProcessId(GetForegroundWindow(), out fpid); uint me=GetCurrentThreadId();
    AttachThreadInput(me,fg,true); bool ok=SetForegroundWindow(h); AttachThreadInput(me,fg,false);
    Thread.Sleep(120); return GetForegroundWindow()==h; }
  public static IntPtr WmGetIcon(IntPtr h,int which){ return SendMessage(h,0x7F,(IntPtr)which,IntPtr.Zero); }
  public static uint WindowDpi(IntPtr h){ return GetDpiForWindow(h); }
  public static int ScreenW(){ return GetSystemMetrics(0); }
  public static int ScreenH(){ return GetSystemMetrics(1); }
  public static void HoldAltTab(){ keybd_event(0x12,0,0,UIntPtr.Zero); Thread.Sleep(80); keybd_event(0x09,0,0,UIntPtr.Zero); }
  public static void ReleaseAltTab(){ keybd_event(0x09,0,2,UIntPtr.Zero); Thread.Sleep(80); keybd_event(0x12,0,2,UIntPtr.Zero); }
  public static int TaskbarTop(){
    IntPtr tb=FindWindow("Shell_TrayWnd",null); if(tb==IntPtr.Zero) return -1;
    RECT r; GetWindowRect(tb,out r); return r.Top;
  }
  public static int RevealTaskbar(int x){
    SetCursorPos(x, GetSystemMetrics(1)-150); Thread.Sleep(140);
    for(int i=0;i<32;i++){ mouse_event(1,0,5,0,UIntPtr.Zero); Thread.Sleep(35); }
    Thread.Sleep(950);
    return TaskbarTop();
  }
}
"@
[DqixUi]::SetProcessDpiAwarenessContext([IntPtr]-4) | Out-Null
$repo = (Resolve-Path (Join-Path $PSScriptRoot '..\..')).Path
if (-not $Dll) { $Dll = Join-Path $repo 'src\DqixAvalonia\bin\Debug\net10.0\DQIXAssetExplorer.Avalonia.dll' }
if (-not $Dotnet) { $Dotnet = 'C:\Users\johnn\AppData\Local\dotnet10\dotnet.exe'; if (-not (Test-Path $Dotnet)) { $Dotnet = 'dotnet' } }
if (-not $Workspace) {
  if ($env:DQIX_WORKSPACE) { $Workspace = $env:DQIX_WORKSPACE }
  else { $Workspace = 'C:/Users/johnn/Desktop/v1-acceptance/ws-a2/a5bbe96f69256d97/b-0cf8eb52468f' }
}
if (-not $OutDir) { $OutDir = Join-Path $repo 'artifacts\avalonia-shell-ui-proof-2026-12-29' }
New-Item -ItemType Directory -Force -Path $OutDir | Out-Null
$OutDir = (Resolve-Path $OutDir).Path
if (-not (Test-Path $Dll)) { throw "Built app not found: $Dll. Run dotnet build first." }
if (-not (Test-Path $Workspace)) { throw "Prepared workspace not found: $Workspace" }
$script:checks = @()
$script:notes = @()
$script:root = $null
$script:hwnd = [IntPtr]::Zero
$script:proc = $null
function Get-El([string]$id) {
  if (-not $script:root) { return $null }
  $cond = New-Object Windows.Automation.PropertyCondition([Windows.Automation.AutomationElement]::AutomationIdProperty, $id)
  return $script:root.FindFirst([Windows.Automation.TreeScope]::Descendants, $cond)
}
function Get-ByType($type) {
  if (-not $script:root) { return @() }
  $cond = New-Object Windows.Automation.PropertyCondition([Windows.Automation.AutomationElement]::ControlTypeProperty, $type)
  return @($script:root.FindAll([Windows.Automation.TreeScope]::Descendants, $cond))
}
function Get-ByName([string]$name) {
  if (-not $script:root) { return $null }
  $cond = New-Object Windows.Automation.PropertyCondition([Windows.Automation.AutomationElement]::NameProperty, $name)
  return $script:root.FindFirst([Windows.Automation.TreeScope]::Descendants, $cond)
}
function Get-MenuItems { return @(Get-ByType ([Windows.Automation.ControlType]::MenuItem)) }
function Rect-Of($el) {
  $r = $el.Current.BoundingRectangle
  return [pscustomobject]@{ X=[int]$r.X; Y=[int]$r.Y; W=[int]$r.Width; H=[int]$r.Height; Right=[int]($r.X+$r.Width); Bottom=[int]($r.Y+$r.Height); Empty=$r.IsEmpty }
}
function Rect-Text($r) { return ("{0},{1} {2}x{3}" -f $r.X,$r.Y,$r.W,$r.H) }
function Get-RowLabel($li) {
  $cond = New-Object Windows.Automation.PropertyCondition([Windows.Automation.AutomationElement]::ControlTypeProperty, [Windows.Automation.ControlType]::Text)
  $texts = $li.FindAll([Windows.Automation.TreeScope]::Descendants, $cond)
  $label = ""
  foreach ($t in $texts) { if ($t.Current.Name) { $label = $t.Current.Name } }
  return $label
}
function Get-ListItems {
  $list = Get-El 'AssetList'
  if (-not $list) { return @() }
  $cond = New-Object Windows.Automation.PropertyCondition([Windows.Automation.AutomationElement]::ControlTypeProperty, [Windows.Automation.ControlType]::ListItem)
  return @($list.FindAll([Windows.Automation.TreeScope]::Children, $cond))
}
function Get-OrderedListItems {
  $pairs = @()
  foreach ($it in (Get-ListItems)) {
    $r = Rect-Of $it
    if (-not $r.Empty) { $pairs += [pscustomobject]@{ Y = $r.Y; El = $it } }
  }
  return @($pairs | Sort-Object Y | ForEach-Object { $_.El })
}
function Get-VisibleRowLabels {
  $items = @(Get-OrderedListItems)
  $labels = @()
  foreach ($it in $items) { $labels += (Get-RowLabel $it) }
  return $labels
}
function Focus-App {
  for ($i = 0; $i -lt 3; $i++) {
    if ([DqixUi]::Focus($script:hwnd)) { Start-Sleep -Milliseconds 180; return $true }
    Start-Sleep -Milliseconds 250
  }
  return $false
}
function Assert-Foreground {
  for ($i = 0; $i -lt 4; $i++) {
    if ([DqixUi]::IsForeground($script:hwnd)) { return $true }
    if ([DqixUi]::Focus($script:hwnd)) { Start-Sleep -Milliseconds 150; return $true }
    Start-Sleep -Milliseconds 250
  }
  throw "App window is not foreground; refusing to send input"
}
function Click-El($el) {
  $r = Rect-Of $el
  [void](Assert-Foreground)
  [void][DqixUi]::Click([int]($r.X + $r.W / 2), [int]($r.Y + $r.H / 2))
  Start-Sleep -Milliseconds 320
}
function Click-Id([string]$id) {
  $el = Get-El $id
  if (-not $el) { throw "Control not found: $id" }
  Click-El $el
}
function Send-Key([byte]$vk) { [void](Assert-Foreground); [DqixUi]::Key($vk); Start-Sleep -Milliseconds 260 }
function Send-CtrlKey([byte]$vk) { [void](Assert-Foreground); [DqixUi]::Ctrl($vk); Start-Sleep -Milliseconds 300 }
function Send-Text([string]$text) { [void](Assert-Foreground); [DqixUi]::Type($text) }
function Send-ShiftTab { [void](Assert-Foreground); [DqixUi]::ShiftTab(); Start-Sleep -Milliseconds 300 }
function Hover-Point([int]$x, [int]$y) { [void](Assert-Foreground); [DqixUi]::Hover($x, $y) }
function Set-TextAtomic([string]$text) { [void](Assert-Foreground); [void][DqixUi]::ReplaceText($text) }
function Move-FocusAway([string]$id) { $el = Get-El $id; if ($el) { try { $el.SetFocus() } catch { }; Start-Sleep -Milliseconds 60 } }
function Wait-Until([scriptblock]$cond, [int]$timeoutMs = 8000) {
  $sw = [Diagnostics.Stopwatch]::StartNew()
  while ($sw.ElapsedMilliseconds -lt $timeoutMs) {
    $ok = & $cond
    if ($ok) { return $true }
    Start-Sleep -Milliseconds 150
  }
  return $false
}
function Shot([string]$name) {
  [void](Assert-Foreground)
  $r = New-Object DqixUi+RECT
  [void][DqixUi]::GetWindowRect($script:hwnd, [ref]$r)
  $w = $r.Right - $r.Left; $h = $r.Bottom - $r.Top
  $bmp = New-Object System.Drawing.Bitmap($w, $h)
  $g = [System.Drawing.Graphics]::FromImage($bmp)
  $hdc = $g.GetHdc()
  [void][DqixUi]::PrintWindow($script:hwnd, $hdc, 2)
  $g.ReleaseHdc($hdc); $g.Dispose()
  $path = Join-Path $OutDir $name
  $bmp.Save($path, [System.Drawing.Imaging.ImageFormat]::Png)
  $bmp.Dispose()
  return $name
}
function Shot-Screen([string]$name) {
  [void](Assert-Foreground)
  $r = New-Object DqixUi+RECT
  [void][DqixUi]::GetWindowRect($script:hwnd, [ref]$r)
  $w = $r.Right - $r.Left; $h = $r.Bottom - $r.Top
  $bmp = New-Object System.Drawing.Bitmap($w, $h)
  $g = [System.Drawing.Graphics]::FromImage($bmp)
  $g.CopyFromScreen($r.Left, $r.Top, 0, 0, (New-Object System.Drawing.Size($w, $h)))
  $g.Dispose()
  $path = Join-Path $OutDir $name
  $bmp.Save($path, [System.Drawing.Imaging.ImageFormat]::Png)
  $bmp.Dispose()
  return $name
}
function Shot-DesktopRegion([string]$name, [int]$x, [int]$y, [int]$w, [int]$h) {
  $bmp = New-Object System.Drawing.Bitmap($w, $h)
  $g = [System.Drawing.Graphics]::FromImage($bmp)
  $g.CopyFromScreen($x, $y, 0, 0, (New-Object System.Drawing.Size($w, $h)))
  $g.Dispose()
  $path = Join-Path $OutDir $name
  $bmp.Save($path, [System.Drawing.Imaging.ImageFormat]::Png)
  $bmp.Dispose()
  return $name
}
function Measure-WindowIcon([IntPtr]$handle, [string]$name) {
  if ($handle -eq [IntPtr]::Zero) {
    return [pscustomobject]@{ Name=$name; Ok=$false; Width=0; Height=0; Visible=0; Opaque=0; Mint=0; NonMint=0; Shot='missing' }
  }
  $ico = [System.Drawing.Icon]::FromHandle($handle)
  $bmp = $ico.ToBitmap()
  $visible = 0; $opaque = 0; $mint = 0; $nonMint = 0
  for ($py = 0; $py -lt $bmp.Height; $py++) {
    for ($px = 0; $px -lt $bmp.Width; $px++) {
      $c = $bmp.GetPixel($px, $py)
      if ($c.A -gt 0) {
        $visible++
        if ($c.A -eq 255) { $opaque++ }
        if ([Math]::Abs($c.R - 133) -le 8 -and $c.G -ge 245 -and [Math]::Abs($c.B - 215) -le 8) { $mint++ } else { $nonMint++ }
      }
    }
  }
  $w = $bmp.Width; $h = $bmp.Height
  $shot = $name + '.png'
  $bmp.Save((Join-Path $OutDir $shot), [System.Drawing.Imaging.ImageFormat]::Png)
  $bmp.Dispose(); $ico.Dispose()
  $ok = ($w -gt 0) -and ($w -eq $h) -and ($opaque -gt 0) -and ($mint -gt 0) -and ($nonMint -eq 0)
  return [pscustomobject]@{ Name=$name; Ok=$ok; Width=$w; Height=$h; Visible=$visible; Opaque=$opaque; Mint=$mint; NonMint=$nonMint; Shot=$shot }
}
function Add-Check([string]$name, [bool]$passed, [string]$evidence) {
  $label = if ($passed) { 'PASS' } else { 'FAIL' }
  Write-Host ("{0} {1} :: {2}" -f $label, $name, $evidence)
  $script:checks += [pscustomobject]@{ name = $name; passed = $passed; evidence = $evidence }
}
function Start-App([string]$wsPath, [string]$prefs, [string]$diag) {
  Remove-Item $prefs,$diag -ErrorAction SilentlyContinue
  $argList = @("`"$Dll`"", '--workspace', "`"$wsPath`"", '--prefs', "`"$prefs`"", '--diag', "`"$diag`"")
  $p = Start-Process -FilePath $Dotnet -ArgumentList $argList -PassThru
  $sw = [Diagnostics.Stopwatch]::StartNew()
  while ($sw.ElapsedMilliseconds -lt 30000) {
    Start-Sleep -Milliseconds 250
    $p.Refresh()
    if ($p.HasExited) { throw "App exited early with code $($p.ExitCode)" }
    if ($p.MainWindowHandle -ne [IntPtr]::Zero) { break }
  }
  if ($p.MainWindowHandle -eq [IntPtr]::Zero) { throw "No main window within 30s" }
  $script:proc = $p
  $script:hwnd = $p.MainWindowHandle
  $script:root = [Windows.Automation.AutomationElement]::FromHandle($script:hwnd)
  [void](Focus-App)
  return $p
}
function Stop-App {
  if ($script:proc -and -not $script:proc.HasExited) {
    [void]$script:proc.CloseMainWindow()
    if (-not $script:proc.WaitForExit(5000)) {
      $script:proc.Kill()
      [void]$script:proc.WaitForExit(3000)
      $script:notes += "process $($script:proc.Id) required Kill after CloseMainWindow timeout"
    } else {
      $script:notes += "process $($script:proc.Id) closed via CloseMainWindow"
    }
  }
  $script:root = $null
  $script:hwnd = [IntPtr]::Zero
  $script:proc = $null
}
$mainPrefs = Join-Path $OutDir 'main-prefs.json'
$mainDiag = Join-Path $OutDir 'main-diag.json'
$errorPrefs = Join-Path $OutDir 'error-prefs.json'
$errorDiag = Join-Path $OutDir 'error-diag.json'
$junction = Join-Path ([IO.Path]::GetTempPath()) ("dqix-ui-proof-junction-" + $PID)
if (Test-Path $junction) { try { [System.IO.Directory]::Delete($junction) } catch { } }
try {
  [void](Start-App $Workspace $mainPrefs $mainDiag)
  $loaded = Wait-Until { ((Get-ListItems).Count -ge 3) -and ((Get-El 'DetailTitle') -ne $null) } 30000
  $title = Get-El 'BrowserTitle'; $detail = Get-El 'DetailTitle'; $items = Get-ListItems
  $firstLabel = if ($items.Count -gt 0) { Get-RowLabel $items[0] } else { '' }
  $shot = Shot '00-shell-loaded.png'
  $pass = $loaded -and $title -and ($title.Current.Name -eq 'Monsters') -and $detail -and ($detail.Current.Name -eq $firstLabel)
  Add-Check 'shell-loads-with-fresh-prefs' $pass ("loaded=$loaded title='{0}' detail='{1}' firstRow='{2}' rows={3} shot=$shot" -f $title.Current.Name, $detail.Current.Name, $firstLabel, $items.Count)

  $nav = Get-El 'NavScrollViewer'; $vr = Rect-Of $nav
  $navIds = @('Nav_monsters','Nav_characters','Nav_equipment','Nav_items','Nav_maps','Nav_skills','Nav_effects','Nav_models','Nav_animations','Nav_textures','Nav_sprites','Nav_audio','Nav_movies','Nav_fonts','Nav_text','Nav_scripts','Nav_datatables','Nav_all','Nav_favorites','Nav_recent','Nav_settings')
  $outside = @(); $maxBottom = 0
  foreach ($id in $navIds) {
    $e = Get-El $id
    if (-not $e) { $outside += "$id=missing"; continue }
    $rr = Rect-Of $e
    if ($rr.Bottom -gt $maxBottom) { $maxBottom = $rr.Bottom }
    if ($rr.Empty -or $rr.Bottom -gt $vr.Bottom -or $rr.Y -lt $vr.Y -or $rr.X -lt $vr.X -or $rr.Right -gt $vr.Right) { $outside += ("$id=" + (Rect-Text $rr)) }
  }
  $scroll = $null
  try { $scroll = $nav.GetCurrentPattern([Windows.Automation.ScrollPattern]::Pattern); $vScroll = $scroll.Current.VerticallyScrollable } catch { $vScroll = $true }
  $settingsRect = Rect-Of (Get-El 'Nav_settings')
  $shot = Shot '01-rail-fit.png'
  $pass = ($outside.Count -eq 0) -and (-not $vScroll)
  Add-Check 'rail-fits-at-150pct' $pass ("viewport=" + (Rect-Text $vr) + " settingsRow=" + (Rect-Text $settingsRect) + " maxRowBottom=$maxBottom rowsChecked=$($navIds.Count) overflow=$($outside -join ';') verticallyScrollable=$vScroll shot=$shot")

  $uiaIconFields = @([Windows.Automation.AutomationElementIdentifiers].GetFields() | Where-Object { $_.Name -match 'Icon' })
  $hSmall = [DqixUi]::WmGetIcon($script:hwnd, 0)
  $hBig = [DqixUi]::WmGetIcon($script:hwnd, 1)
  $hSmall2 = [DqixUi]::WmGetIcon($script:hwnd, 2)
  $iconSmall = Measure-WindowIcon $hSmall '22-window-icon-small'
  $iconBig = Measure-WindowIcon $hBig '22-window-icon-big'
  $iconDpi = [DqixUi]::WindowDpi($script:hwnd)
  $expectedSmall = [int][Math]::Round(16 * $iconDpi / 96.0)
  $expectedBig = [int][Math]::Round(32 * $iconDpi / 96.0)
  $brand = Get-El 'TopBarBrandIcon'
  $brandRect = if ($brand) { Rect-Of $brand } else { $null }
  $expectedBrand = [int][Math]::Round(24 * $iconDpi / 96.0)
  $brandOk = ($brand -ne $null) -and ($brandRect.W -eq $expectedBrand) -and ($brandRect.H -eq $expectedBrand)
  [void](Assert-Foreground)
  $screenW = [DqixUi]::ScreenW(); $screenH = [DqixUi]::ScreenH()
  $tbTop = [DqixUi]::RevealTaskbar(1200)
  $tbShot = Shot-DesktopRegion '23-taskbar-icon.png' 0 ($screenH - 120) $screenW 120
  [void][DqixUi]::SetCursorPos(700, 400)
  Start-Sleep -Milliseconds 350
  [void](Assert-Foreground)
  [DqixUi]::HoldAltTab()
  try {
    Start-Sleep -Milliseconds 850
    $altShot = Shot-DesktopRegion '24-alttab-icon.png' 120 170 ([Math]::Min(1680, $screenW - 120)) ([Math]::Min(720, $screenH - 170))
    [DqixUi]::Key(0x1B)
    Start-Sleep -Milliseconds 150
  } finally {
    [DqixUi]::ReleaseAltTab()
  }
  Start-Sleep -Milliseconds 500
  [void](Focus-App)
  $tbVisible = ($tbTop -gt 0) -and ($tbTop -le ($screenH - 40))
  $iconPass = ($hSmall -ne [IntPtr]::Zero) -and ($hBig -ne [IntPtr]::Zero) -and $iconSmall.Ok -and $iconBig.Ok -and ($iconSmall.Width -eq $expectedSmall) -and ($iconBig.Width -eq $expectedBig) -and $brandOk -and $tbVisible
  $iconEv = "uiaIconPropertyCount=$($uiaIconFields.Count) (UI Automation has no window-icon property; icon checked with Win32) dpi=$iconDpi expectedSmall=$($expectedSmall)px expectedBig=$($expectedBig)px WM_GETICON small=0x$('{0:X}' -f $hSmall.ToInt64()) big=0x$('{0:X}' -f $hBig.ToInt64()) small2=0x$('{0:X}' -f $hSmall2.ToInt64()) smallRender=$($iconSmall.Width)x$($iconSmall.Height) visible=$($iconSmall.Visible) opaque=$($iconSmall.Opaque) mint=$($iconSmall.Mint) nonMint=$($iconSmall.NonMint) bigRender=$($iconBig.Width)x$($iconBig.Height) visible=$($iconBig.Visible) opaque=$($iconBig.Opaque) mint=$($iconBig.Mint) nonMint=$($iconBig.NonMint) topBarBrand=$(if($brand){'present'}else{'missing'}) topBarSize=$($brandRect.W)x$($brandRect.H) taskbarTop=$tbTop taskbarVisible=$tbVisible shots=$($iconSmall.Shot),$($iconBig.Shot),$tbShot,$altShot,00-shell-loaded.png"
  Add-Check 'window-icon-set-not-default' $iconPass $iconEv

  $fg = Focus-App
  Click-Id 'ExportButton'
  $menu = Get-MenuItems
  $names = @($menu | ForEach-Object { $_.Current.Name })
  $disabled = @($menu | Where-Object { -not $_.Current.IsEnabled } | ForEach-Object { $_.Current.Name })
  $rects = @($menu | ForEach-Object { Rect-Text (Rect-Of $_) })
  $shot = Shot-Screen '02-export-menu.png'
  $pass = $fg -and ($menu.Count -eq 2) -and (@($menu | Where-Object { $_.Current.Name -match 'Export service not connected' -and -not $_.Current.IsEnabled }).Count -eq 1) -and (@($menu | Where-Object { $_.Current.Name -match 'Open Files tab' -and $_.Current.IsEnabled }).Count -eq 1)
  Add-Check 'export-menu-real-click' $pass ("foreground=$fg items=" + ($names -join ' | ') + " disabled=" + ($disabled -join ' | ') + " rects=" + ($rects -join ';') + " shot=$shot")

  Send-Key 0x1B
  $after = (Get-MenuItems).Count
  Add-Check 'escape-closes-export-menu' ($after -eq 0) ("menuItemsAfterEscape=$after")

  [void](Focus-App)
  Click-Id 'GameSelectorButton'
  $menu = Get-MenuItems
  $names = @($menu | ForEach-Object { $_.Current.Name })
  $rects = @($menu | ForEach-Object { Rect-Text (Rect-Of $_) })
  $shot = Shot-Screen '03-game-selector-menu.png'
  $pass = ($menu.Count -eq 2) -and (@($menu | Where-Object { $_.Current.Name -match 'prepared workspace' -and -not $_.Current.IsEnabled }).Count -eq 1) -and (@($menu | Where-Object { $_.Current.Name -match 'Workspace settings' -and $_.Current.IsEnabled }).Count -eq 1)
  Add-Check 'game-selector-menu-real-click' $pass ("items=" + ($names -join ' | ') + " disabledCount=" + @($menu | Where-Object { -not $_.Current.IsEnabled }).Count + " rects=" + ($rects -join ';') + " shot=$shot")

  Send-Key 0x1B
  $after = (Get-MenuItems).Count
  Add-Check 'escape-closes-game-selector-menu' ($after -eq 0) ("menuItemsAfterEscape=$after")

  [void](Focus-App)
  Click-Id 'SettingsGearButton'
  $heading = Get-El 'SettingsHeading'; $sub = Get-El 'SettingsSubtitle'
  $shot = Shot '04-settings-view.png'
  $pass = ($heading -ne $null) -and ($heading.Current.Name -eq 'Settings') -and ($sub -ne $null)
  Add-Check 'settings-gear-real-click' $pass ("heading='{0}' subtitle='{1}' shot=$shot" -f $(if($heading){$heading.Current.Name}else{'missing'}), $(if($sub){$sub.Current.Name}else{'missing'}))
  if (Get-El 'Nav_monsters') { Click-Id 'Nav_monsters'; Start-Sleep -Milliseconds 600 }

  [void](Focus-App)
  Click-Id 'SortButton'
  $menu = Get-MenuItems
  $names = @($menu | ForEach-Object { $_.Current.Name })
  $shot = Shot-Screen '05-sort-menu.png'
  $tokens = @('Default order','Name .A.Z.','Name .Z.A.','Category, then name','Size .largest first.')
  $missing = @($tokens | Where-Object { $t = $_; @($names | Where-Object { $_ -match $t }).Count -eq 0 })
  Add-Check 'sort-menu-real-click' (($menu.Count -eq 5) -and ($missing.Count -eq 0)) ("items=" + ($names -join ' | ') + " missing=" + ($missing -join ',') + " shot=$shot")

  $labelsBefore = @(Get-VisibleRowLabels)
  $menu = Get-MenuItems
  $target = @($menu | Where-Object { $_.Current.Name -match 'Name .Z.A.' })[0]
  if ($target) { Click-El $target }
  Start-Sleep -Milliseconds 900
  $labelsAfter = @(Get-VisibleRowLabels)
  $menuLeft = (Get-MenuItems).Count
  $shot = Shot '06-sort-z-a.png'
  $orderChanged = (($labelsBefore -join '|') -ne ($labelsAfter -join '|')) -and ($labelsAfter.Count -ge 1) -and ($labelsAfter[-1] -eq $labelsBefore[0])
  Add-Check 'sort-option-real-click-reorders' ($orderChanged -and ($menuLeft -eq 0)) ("rowsBefore=" + ($labelsBefore -join ' | ') + " rowsAfter=" + ($labelsAfter -join ' | ') + " menuItemsLeft=$menuLeft shot=$shot")

  Click-Id 'SortButton'; Start-Sleep -Milliseconds 350
  $menu2 = Get-MenuItems
  $defaultItem = @($menu2 | Where-Object { $_.Current.Name -match 'Default order' })[0]
  if ($defaultItem) { Click-El $defaultItem }
  Start-Sleep -Milliseconds 900
  $labelsReset = @(Get-VisibleRowLabels)
  $resetMenuLeft = (Get-MenuItems).Count
  $shot = Shot '06b-sort-default-restored.png'
  Add-Check 'sort-default-order-real-click-restores' ((($labelsReset -join '|') -eq ($labelsBefore -join '|')) -and ($resetMenuLeft -eq 0)) ("rows=" + ($labelsReset -join ' | ') + " menuItemsLeft=$resetMenuLeft shot=$shot")
function Get-FocusInfo {
  $fe = [Windows.Automation.AutomationElement]::FocusedElement
  if (-not $fe) { return $null }
  $c = $fe.Current
  return [pscustomobject]@{ Type=$c.ControlType.ProgrammaticName; Id=$c.AutomationId; Name=$c.Name }
}
function Test-Hidden([string]$id) {
  $e = Get-El $id
  return (($e -eq $null) -or $e.Current.IsOffscreen)
}
function Get-TooltipNames {
  $tips = Get-ByType ([Windows.Automation.ControlType]::ToolTip)
  return @($tips | ForEach-Object { $_.Current.Name } | Where-Object { $_ })
}

  [void](Focus-App)
  $preFilterItems = Get-ListItems
  $allBefore = $preFilterItems.Count
  $preFilterLabels = @(Get-VisibleRowLabels)
  $preNonSlime = @($preFilterLabels | Where-Object { $_ -notmatch 'slime' })
  Click-Id 'BrowserFilterBox'
  $filterFocus = Get-FocusInfo
  Set-TextAtomic 'slime'
  Move-FocusAway 'Nav_monsters'
  Start-Sleep -Milliseconds 900
  $filterBoxNow = Get-El 'BrowserFilterBox'
  $filterValueTyped = $filterBoxNow.GetCurrentPattern([Windows.Automation.ValuePattern]::Pattern).Current.Value
  $filtered = Get-ListItems
  $filteredLabels = @(Get-VisibleRowLabels)
  $nonSlime = @($filteredLabels | Where-Object { $_ -notmatch 'slime' })
  $shot = Shot '07-filter-slime.png'
  $pass = ($filterValueTyped -eq 'slime') -and ($filteredLabels.Count -ge 1) -and ($nonSlime.Count -eq 0) -and ($preNonSlime.Count -ge 1)
  Add-Check 'browser-filter-real-typing' $pass ("typedValue='$filterValueTyped' focusedId='$($filterFocus.Id)' beforeRows=$allBefore labelsBefore=" + ($preFilterLabels -join ' | ') + " afterRows=$($filtered.Count) labelsAfter=" + ($filteredLabels -join ' | ') + " nonSlime=$($nonSlime -join ' | ') shot=$shot")
  Click-Id 'BrowserFilterBox'
  $focusBeforeEsc = Get-FocusInfo
  [void](Assert-Foreground); [DqixUi]::Key(0x1B); Move-FocusAway 'Nav_monsters'
  Start-Sleep -Milliseconds 900
  $filterBox = Get-El 'BrowserFilterBox'
  $vp = $filterBox.GetCurrentPattern([Windows.Automation.ValuePattern]::Pattern)
  $escapedValue = $vp.Current.Value
  $restoredLabels = @(Get-VisibleRowLabels)
  $restoredNonSlime = @($restoredLabels | Where-Object { $_ -notmatch 'slime' })
  $restoredChanged = (($restoredLabels -join '|') -ne ($filteredLabels -join '|'))
  Add-Check 'escape-clears-browser-filter' (($escapedValue -eq '') -and $restoredChanged -and ($restoredNonSlime.Count -ge 1)) ("focusBeforeEscape='$($focusBeforeEsc.Id)' filterValueAfterEscape='$escapedValue' restoredRows={0} restoredLabels={1} nonSlimeRestored={2}" -f $restoredLabels.Count, ($restoredLabels -join ' | '), ($restoredNonSlime -join ' | '))
  if ($escapedValue -ne '') {
    Click-Id 'BrowserFilterBox'; Set-TextAtomic ''; Move-FocusAway 'Nav_monsters'; Start-Sleep -Milliseconds 800
  }

  [void](Focus-App)
  $grid = Get-El 'StageGridToggle'
  $toggle = $grid.GetCurrentPattern([Windows.Automation.TogglePattern]::Pattern)
  $gridBefore = $toggle.Current.ToggleState.ToString()
  Click-El $grid; Start-Sleep -Milliseconds 400
  $gridOff = $toggle.Current.ToggleState.ToString()
  $shot = Shot '08-grid-off.png'
  Click-El $grid; Start-Sleep -Milliseconds 400
  $gridOn = $toggle.Current.ToggleState.ToString()
  Add-Check 'grid-toggle-real-click' (($gridBefore -eq 'On') -and ($gridOff -eq 'Off') -and ($gridOn -eq 'On')) ("toggleState $gridBefore -> $gridOff -> $gridOn shot=$shot")

  [void](Focus-App)
  $navBefore = Rect-Of (Get-El 'NavScrollViewer')
  Click-Id 'CollapseNavButton'; Start-Sleep -Milliseconds 450
  $navHidden = Test-Hidden 'NavScrollViewer'
  $navRestore = Get-El 'NavRestoreButton'
  $nr = if ($navRestore) { Rect-Of $navRestore } else { $null }
  $nrHelp = if ($navRestore) { $navRestore.Current.HelpText } else { '' }
  $nrName = if ($navRestore) { $navRestore.Current.Name } else { '' }
  $tipNames = @()
  if ($navRestore) {
    Hover-Point ([int]($nr.X + $nr.W / 2)) ([int]($nr.Y + $nr.H / 2)); Start-Sleep -Milliseconds 800
    $tipNames = Get-TooltipNames
  }
  $shot = Shot-Screen '09-nav-collapsed-restore-strip.png'
  $navPass = $navHidden -and $navRestore -and (-not $navRestore.Current.IsOffscreen) -and ($nr.W -ge 50) -and ($nr.H -ge 800) -and ($nrHelp -match 'Show library rail') -and ($nrName -match 'Show library rail')
  if ($navRestore) {
    Click-El $navRestore; Start-Sleep -Milliseconds 650
    $navAfter = Rect-Of (Get-El 'NavScrollViewer')
    $restoreHidden = Test-Hidden 'NavRestoreButton'
    $navPass = $navPass -and $restoreHidden -and ([Math]::Abs($navAfter.W - $navBefore.W) -le 4)
    Add-Check 'nav-collapse-and-restore-real-click' $navPass ("restoreRect=" + (Rect-Text $nr) + " restoreName='$nrName' helpText='$nrHelp' tooltipUI=" + ($tipNames -join ' | ') + " navWidth $($navBefore.W)->$($navAfter.W) restoreHiddenAfterClick=$restoreHidden shot=$shot")
  } else {
    Add-Check 'nav-collapse-and-restore-real-click' $false ("restore button missing; shot=$shot")
  }

  [void](Focus-App)
  $browserBefore = Rect-Of (Get-El 'AssetList')
  Click-Id 'CollapseBrowserButton'
  [void](Wait-Until { Test-Hidden 'AssetList' } 2500)
  Start-Sleep -Milliseconds 250
  $listHidden = Test-Hidden 'AssetList'
  $listElHidden = Get-El 'AssetList'
  $listStateAfterCollapse = if ($listElHidden) { 'exists offscreen=' + $listElHidden.Current.IsOffscreen + ' rect=' + (Rect-Text (Rect-Of $listElHidden)) } else { 'missing' }
  $br = Get-El 'BrowserRestoreButton'
  $brr = if ($br) { Rect-Of $br } else { $null }
  $brHelp = if ($br) { $br.Current.HelpText } else { '' }
  $brName = if ($br) { $br.Current.Name } else { '' }
  $tipNames = @()
  if ($br) {
    Hover-Point ([int]($brr.X + $brr.W / 2)) ([int]($brr.Y + $brr.H / 2)); Start-Sleep -Milliseconds 800
    $tipNames = Get-TooltipNames
  }
  $shot = Shot-Screen '10-browser-collapsed-restore-strip.png'
  $brPass = $listHidden -and $br -and (-not $br.Current.IsOffscreen) -and ($brr.W -ge 50) -and ($brr.H -ge 800) -and ($brHelp -match 'Show asset list') -and ($brName -match 'Show asset list')
  if ($br) {
    Click-El $br
    [void](Wait-Until { (Get-El 'AssetList') -ne $null -and -not (Get-El 'AssetList').Current.IsOffscreen } 2500)
    Start-Sleep -Milliseconds 250
    $listAfter = Rect-Of (Get-El 'AssetList')
    $brHidden = Test-Hidden 'BrowserRestoreButton'
    $brPass = $brPass -and $brHidden -and ([Math]::Abs($listAfter.W - $browserBefore.W) -le 4)
    Add-Check 'browser-collapse-and-restore-real-click' $brPass ("restoreRect=" + (Rect-Text $brr) + " restoreName='$brName' helpText='$brHelp' tooltipUI=" + ($tipNames -join ' | ') + " assetListAfterCollapse=$listStateAfterCollapse assetListWidth $($browserBefore.W)->$($listAfter.W) restoreHiddenAfterClick=$brHidden shot=$shot")
  } else {
    Add-Check 'browser-collapse-and-restore-real-click' $false ("restore button missing; shot=$shot")
  }

  [void](Focus-App)
  Click-Id 'Tab_Animations'; Start-Sleep -Milliseconds 500
  $stageGone = Test-Hidden 'StageGridToggle'
  $animHeading = Get-ByName 'Animation resources'
  $animHeadingName = if ($animHeading) { $animHeading.Current.Name } else { 'missing' }
  $shot = Shot '11-animations-tab.png'
  Click-Id 'Tab_Statistics'; Start-Sleep -Milliseconds 500
  $statSub = Get-ByName 'Values from the existing semantic index.'
  $statSubName = if ($statSub) { $statSub.Current.Name } else { 'missing' }
  $animGone = (Get-ByName 'Animation resources') -eq $null
  $shot2 = Shot '12-statistics-tab.png'
  Click-Id 'Tab_Preview'; Start-Sleep -Milliseconds 500
  $stageBack = -not (Test-Hidden 'StageGridToggle')
  Add-Check 'tab-switch-real-click' ($stageGone -and ($animHeading -ne $null) -and ($statSub -ne $null) -and $animGone -and $stageBack) ("animations: stageHidden=$stageGone heading='$animHeadingName' statistics: subtitle='$statSubName' animHeadingGone=$animGone previewStageBack=$stageBack shots=$shot,$shot2")

  [void](Focus-App)
  $items = @(Get-OrderedListItems)
  if ($items.Count -ge 3) {
    $target = $items[1]; $targetLabel = Get-RowLabel $target; $nextLabel = Get-RowLabel $items[2]
    Click-El $target; Start-Sleep -Milliseconds 600
    $detailNow = (Get-El 'DetailTitle').Current.Name
    $sel = $target.GetCurrentPattern([Windows.Automation.SelectionItemPattern]::Pattern).Current.IsSelected
    $shot = Shot '13-asset-row-selected.png'
    Add-Check 'asset-row-real-click-selects' (($detailNow -eq $targetLabel) -and $sel) ("clickedRow='$targetLabel' detailTitle='$detailNow' selectionItemIsSelected=$sel shot=$shot")
  } else {
    Add-Check 'asset-row-real-click-selects' $false ("not enough rows: $($items.Count)")
  }

  if ($targetLabel) {
    [DqixUi]::Key(0x28); Start-Sleep -Milliseconds 700
    $detailDown = (Get-El 'DetailTitle').Current.Name
    $fiDown = Get-FocusInfo
    $shot = Shot '14-asset-list-keyboard-down.png'
    [DqixUi]::Key(0x26); Start-Sleep -Milliseconds 650
    $detailUp = (Get-El 'DetailTitle').Current.Name
    Add-Check 'asset-list-keyboard-traversal' (($detailDown -eq $nextLabel) -and ($fiDown.Type -match 'ListItem') -and ($detailUp -eq $targetLabel)) ("Down: detail '$detailNow' -> '$detailDown' expected '$nextLabel' focusedType=$($fiDown.Type); Up: detail '$detailUp' expected '$targetLabel' shot=$shot")
  } else {
    Add-Check 'asset-list-keyboard-traversal' $false "no target row from previous step"
  }

  [void](Focus-App)
  Click-Id 'Nav_monsters'; Start-Sleep -Milliseconds 450
  $f0 = Get-FocusInfo
  Send-Key 0x09; $f1 = Get-FocusInfo
  Send-Key 0x09; $f2 = Get-FocusInfo
  [DqixUi]::ShiftTab(); Start-Sleep -Milliseconds 320
  $f3 = Get-FocusInfo
  $shot = Shot '15-rail-keyboard-tab.png'
  $pass = ($f0.Id -eq 'Nav_monsters') -and ($f1.Id -eq 'Nav_characters') -and ($f2.Id -eq 'Nav_equipment') -and ($f3.Id -eq 'Nav_characters')
  Add-Check 'rail-keyboard-tab-traversal' $pass ("clickNav=$($f0.Id) Tab->$($f1.Id) Tab->$($f2.Id) Shift+Tab->$($f3.Id) names=$($f1.Name),$($f2.Name),$($f3.Name) shot=$shot")

  [void](Focus-App)
  Click-Id 'Nav_monsters'; Start-Sleep -Milliseconds 350
  $beforeFocus = Get-FocusInfo
  Send-CtrlKey 0x4B; Start-Sleep -Milliseconds 400
  $fk = Get-FocusInfo
  $shot = Shot '16-ctrl-k-search-focus.png'
  Add-Check 'ctrl-k-focuses-search' (($fk.Id -eq 'GlobalSearchBox') -and ($fk.Type -match 'Edit')) ("before=$($beforeFocus.Id) afterCtrlK=$($fk.Id) type=$($fk.Type) shot=$shot")

  [void](Focus-App)
  Click-Id 'Nav_monsters'; Start-Sleep -Milliseconds 350
  $beforeFocus = Get-FocusInfo
  Send-CtrlKey 0x46; Start-Sleep -Milliseconds 400
  $ff = Get-FocusInfo
  Add-Check 'ctrl-f-focuses-search' (($ff.Id -eq 'GlobalSearchBox') -and ($ff.Type -match 'Edit')) ("before=$($beforeFocus.Id) afterCtrlF=$($ff.Id) type=$($ff.Type)")

  $clear0 = Get-El 'GlobalSearchClearButton'
  $clearBefore = ($clear0 -ne $null) -and (-not $clear0.Current.IsOffscreen)
  $searchFocus = Get-FocusInfo
  if ($searchFocus.Id -ne 'GlobalSearchBox') { Click-Id 'GlobalSearchBox' }
  $searchFocusBefore = Get-FocusInfo
  Set-TextAtomic 'slime'
  Move-FocusAway 'Nav_monsters'
  Start-Sleep -Milliseconds 1000
  $searchEl = Get-El 'GlobalSearchBox'
  $vpS = $searchEl.GetCurrentPattern([Windows.Automation.ValuePattern]::Pattern)
  $searchVal = $vpS.Current.Value
  $clearNow = Get-El 'GlobalSearchClearButton'
  $clearRect = if ($clearNow) { Rect-Of $clearNow } else { $null }
  $titleEl = Get-El 'BrowserTitle'; $titleSearch = if ($titleEl) { $titleEl.Current.Name } else { '' }
  $searchItems = Get-ListItems
  $searchLabels = @($searchItems | ForEach-Object { Get-RowLabel $_ })
  $shot = Shot '17-search-active-clear-button.png'
  $clearShown = $clearNow -and (-not $clearNow.Current.IsOffscreen) -and ($clearRect.W -ge 36) -and ($clearRect.H -ge 36)
  if ($clearNow) { Click-El $clearNow; Start-Sleep -Milliseconds 1200 }
  $valAfter = $vpS.Current.Value
  $clearAfterHidden = Test-Hidden 'GlobalSearchClearButton'
  $titleAfterEl = Get-El 'BrowserTitle'; $titleAfter = if ($titleAfterEl) { $titleAfterEl.Current.Name } else { '' }
  $itemsAfterSearch = Get-ListItems
  $shot2 = Shot '18-search-cleared.png'
  $pass = (-not $clearBefore) -and ($searchVal -eq 'slime') -and $clearShown -and ($titleSearch -ne 'Monsters') -and ($searchItems.Count -ge 1) -and ($valAfter -eq '') -and $clearAfterHidden -and ($titleAfter -eq 'Monsters') -and ($itemsAfterSearch.Count -ge 1)
  $clearRectText = if ($clearRect) { Rect-Text $clearRect } else { 'missing' }
  Add-Check 'search-clear-button-real-click' $pass ("focusBeforeTyping='$($searchFocusBefore.Id)' typed='$searchVal' clearVisibleBeforeTyping=$clearBefore clearRect=$clearRectText activeTitle='$titleSearch' activeRows=$($searchItems.Count) labels=" + ($searchLabels -join ' | ') + " afterClick: value='$valAfter' clearHidden=$clearAfterHidden title='$titleAfter' rows=$($itemsAfterSearch.Count) shots=$shot,$shot2")

  $disabledIds = @('FitToViewButton','ViewportScreenshotButton','ExpandViewportButton')
  $state = @(); $allDisabled = $true
  foreach ($id in $disabledIds) {
    $e = Get-El $id
    if (-not $e) { $state += "$id=missing"; $allDisabled = $false }
    else { $en = $e.Current.IsEnabled; $state += "$id enabled=$en"; if ($en) { $allDisabled = $false } }
  }
  $shot = Shot '19-disabled-stage-controls.png'
  Add-Check 'disabled-stage-controls-remain-disabled' $allDisabled (($state -join '; ') + " shot=$shot")

  $diagObj = if (Test-Path $mainDiag) { Get-Content -Raw $mainDiag | ConvertFrom-Json } else { $null }
  $pass = ($diagObj -ne $null) -and $diagObj.Workspace -and (-not $diagObj.LoadError)
  Add-Check 'main-diagnostics-written' $pass ("diagWorkspace='$($diagObj.Workspace)' loadError='$($diagObj.LoadError)' browserItems=$($diagObj.BrowserItemCount) selected='$($diagObj.SelectedAssetName)'")
  Stop-App

  [void](Start-App $junction $errorPrefs $errorDiag)
  $shown = Wait-Until { (Get-El 'WorkspaceUnavailableTitle') -ne $null } 15000
  $wTitle = Get-El 'WorkspaceUnavailableTitle'
  $pathEl = Get-El 'WorkspacePathTried'
  $errEl = Get-El 'WorkspaceLoadError'
  $retry = Get-El 'RetryWorkspaceButton'
  $pathText = if ($pathEl) { $pathEl.Current.Name } else { '' }
  $errText = if ($errEl) { $errEl.Current.Name } else { '' }
  $navGone = Test-Hidden 'NavScrollViewer'; $listGone = Test-Hidden 'AssetList'; $titleGone = Test-Hidden 'BrowserTitle'
  $shot = Shot '20-workspace-unavailable.png'
  $pathMatch = ((($pathText -replace '/','\').TrimEnd('\').ToLowerInvariant()) -eq (($junction -replace '/','\').TrimEnd('\').ToLowerInvariant()))
  $wName = if ($wTitle) { $wTitle.Current.Name } else { 'missing' }
  $retryEnabled = if ($retry) { $retry.Current.IsEnabled } else { $false }
  $pass = $shown -and ($wName -eq 'Workspace unavailable') -and $pathMatch -and ($errText -match 'Workspace folder not found') -and $retry -and $retryEnabled -and $navGone -and $listGone -and $titleGone
  Add-Check 'error-state-hides-shell-shows-path-and-retry' $pass ("title='$wName' pathTried='$pathText' pathMatch=$pathMatch loadError='$errText' retryEnabled=$retryEnabled shellHidden: nav=$navGone assetList=$listGone browserTitle=$titleGone shot=$shot")

  $diagErr = if (Test-Path $errorDiag) { Get-Content -Raw $errorDiag | ConvertFrom-Json } else { $null }
  $errPathOk = ($diagErr -ne $null) -and ((($diagErr.AttemptedWorkspace -replace '/','\').TrimEnd('\').ToLowerInvariant()) -eq (($junction -replace '/','\').TrimEnd('\').ToLowerInvariant()))
  $errDiagPass = $errPathOk -and ($diagErr.LoadError -match 'Workspace folder not found') -and (-not $diagErr.Workspace)
  Add-Check 'error-diagnostics-written' $errDiagPass ("attemptedWorkspace='$($diagErr.AttemptedWorkspace)' loadError='$($diagErr.LoadError)' workspace='$($diagErr.Workspace)'")

  [void](Focus-App)
  $wsBack = $Workspace -replace '/','\'
  $mkText = ''
  try { New-Item -ItemType Junction -Path $junction -Target $wsBack -ErrorAction Stop | Out-Null; $mkText = 'junction created' } catch { $mkText = 'junction error: ' + $_.Exception.Message }
  $junctionOk = Test-Path $junction
  Click-Id 'RetryWorkspaceButton'
  $recovered = Wait-Until { ((Get-El 'NavScrollViewer') -ne $null) -and (-not (Get-El 'NavScrollViewer').Current.IsOffscreen) -and ((Get-ListItems).Count -ge 1) -and (Test-Hidden 'WorkspaceUnavailableTitle') } 30000
  $rtitleEl = Get-El 'BrowserTitle'; $rtitle = if ($rtitleEl) { $rtitleEl.Current.Name } else { '' }
  $rdetailEl = Get-El 'DetailTitle'; $rdetail = if ($rdetailEl) { $rdetailEl.Current.Name } else { '' }
  $rshot = Shot '21-workspace-recovered.png'
  $diagRec = if (Test-Path $errorDiag) { Get-Content -Raw $errorDiag | ConvertFrom-Json } else { $null }
  $pass = $junctionOk -and $recovered -and ($rtitle -eq 'Monsters') -and ($rdetailEl -ne $null) -and ($diagRec -ne $null) -and $diagRec.Workspace -and (-not $diagRec.LoadError)
  Add-Check 'retry-button-real-click-loads-workspace' $pass ("junctionCreated=$junctionOk mklink='$mkText' recovered=$recovered title='$rtitle' detail='$rdetail' diagWorkspace='$($diagRec.Workspace)' diagLoadError='$($diagRec.LoadError)' shot=$rshot")
  Stop-App
} catch {
  Add-Check 'run-aborted' $false ("exception: " + $_.Exception.Message + " at line " + $_.InvocationInfo.ScriptLineNumber)
} finally {
  if ($script:proc) { Stop-App }
  if (Test-Path $junction) { try { [System.IO.Directory]::Delete($junction) } catch { } }
  $left = @()
  try { $left = @(Get-CimInstance Win32_Process -Filter "Name='dotnet.exe'" | Where-Object { $_.CommandLine -like "*$Dll*" }) } catch { }
  $leftText = if ($left.Count -gt 0) { ' pids=' + (($left | ForEach-Object { $_.ProcessId }) -join ',') } else { '' }
  Add-Check 'no-app-process-left' ($left.Count -eq 0) ("matchingDotnetProcesses=$($left.Count)$leftText")
}

$passedCount = @($script:checks | Where-Object { $_.passed }).Count
$total = $script:checks.Count
$summary = [pscustomobject]@{
  kind = 'dqix-avalonia-shell-ui-proof'
  timestampUtc = (Get-Date).ToUniversalTime().ToString('yyyy-MM-ddTHH:mm:ss.fffZ')
  appDll = $Dll
  workspace = $Workspace
  generatedBy = 'tests/qa/Invoke-DqixAvaloniaShellUiProof.ps1'
  passed = $passedCount
  failed = $total - $passedCount
  total = $total
  allPassed = (($total -gt 0) -and ($passedCount -eq $total))
  checks = $script:checks
  notes = $script:notes
}
$summary | ConvertTo-Json -Depth 6 | Set-Content -Encoding UTF8 (Join-Path $OutDir 'summary.json')
$lines = @($script:checks | ForEach-Object { $l = if ($_.passed) { 'PASS' } else { 'FAIL' }; "$l $($_.name) :: $($_.evidence)" })
Set-Content -Encoding UTF8 (Join-Path $OutDir 'summary.txt') $lines
Write-Host ("SUMMARY passed=$passedCount failed=$($total - $passedCount) total=$total outDir=$OutDir")
if (($total -eq 0) -or ($passedCount -ne $total)) { exit 1 } else { exit 0 }
