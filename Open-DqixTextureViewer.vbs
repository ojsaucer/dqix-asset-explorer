' Launches the private DQIX texture viewer without leaving a console window open.
' Double-click this file to start the app. The loading window appears while the
' catalog is verified; errors are reported in a dialog and a startup diagnostic.
'
' The Symbols pane is pinned to SYMBOL_LIBRARY_CANDIDATE_BANKS_20261016_J. Its 58 extra
' contexts are candidate palette banks: not admitted game palettes and not native consumer
' bindings. They are listed and previewable by default alongside the proven and diagnostic
' contexts, each labelled with its own evidence class, and are never auto-selected over a
' proven context. Nothing here admits a palette, activates a package or changes a native byte.
Option Explicit
Dim shell, fso, here, command, result
Set shell = CreateObject("WScript.Shell")
Set fso = CreateObject("Scripting.FileSystemObject")
here = fso.GetParentFolderName(WScript.ScriptFullName)
command = "powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File """ & here & "\Start-DqixTextureViewer.ps1""" & _
    " -SymbolPackageRelative ""SYMBOL_LIBRARY_CANDIDATE_BANKS_20261016_J""" & _
    " -SymbolManifestSHA256 ""66FB16A8C417E37A8F87673DB8F139B29906C7F4D10BC17D0DD26502F56AF96A"""
' Window style 0 creates no console/terminal window at all. That hidden startup state
' would otherwise be applied to the process's first window (the loading form), so
' Start-DqixTextureViewer.ps1 explicitly re-shows that form. True = wait for the
' viewer so failures can be reported.
result = shell.Run(command, 0, True)
If result <> 0 Then
    MsgBox "The DQIX viewer exited with code " & result & "." & vbCrLf & vbCrLf & _
        "A startup diagnostic may be available under VIEWER_USER_DATA\startup-cache.", _
        vbExclamation, "DQIX viewer"
End If
