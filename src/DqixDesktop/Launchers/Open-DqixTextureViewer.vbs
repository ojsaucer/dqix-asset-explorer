' Hidden entry point. It starts the viewer application directly, so the release needs no script.
' The application shows its own startup error; this message appears only when it exits non-zero
' with no window to show it.
Option Explicit
Dim shell, fso, here, exe, result
Set shell = CreateObject("WScript.Shell")
Set fso = CreateObject("Scripting.FileSystemObject")
here = fso.GetParentFolderName(WScript.ScriptFullName)
exe = fso.BuildPath(here, "DQIXAssetExplorer.exe")
If Not fso.FileExists(exe) Then exe = fso.BuildPath(fso.GetParentFolderName(here), "DQIXAssetExplorer.exe")
If Not fso.FileExists(exe) Then exe = fso.BuildPath(fso.GetParentFolderName(fso.GetParentFolderName(here)), "DQIXAssetExplorer.exe")
If Not fso.FileExists(exe) Then exe = fso.BuildPath(fso.GetParentFolderName(fso.GetParentFolderName(fso.GetParentFolderName(here))), "DQIXAssetExplorer.exe")
If Not fso.FileExists(exe) Then
    MsgBox "DQIXAssetExplorer.exe is missing beside " & here & " or its parent folders.", vbExclamation, "DQIX viewer"
    WScript.Quit 2
End If
result = shell.Run(Chr(34) & exe & Chr(34), 0, True)
If result <> 0 Then
    MsgBox "DQIX viewer exited with code " & result & "." & vbCrLf & _
        "To see the cause, run this program in a shell:" & vbCrLf & exe, _
        vbExclamation, "DQIX viewer"
End If
