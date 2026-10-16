' Launches the private DQIX texture viewer without leaving a console window open.
' Double-click this file to start the app. The loading window appears while the
' catalog is verified; errors are reported in a dialog and a startup diagnostic.
Option Explicit
Dim shell, fso, here, command, result
Set shell = CreateObject("WScript.Shell")
Set fso = CreateObject("Scripting.FileSystemObject")
here = fso.GetParentFolderName(WScript.ScriptFullName)
command = "powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File """ & here & "\Start-DqixTextureViewer.ps1""" & _
    " -SymbolPackageRelative ""SYMBOL_LIBRARY_DIAGNOSTIC_20261014_H""" & _
    " -SymbolManifestSHA256 ""1AE3776EBE13FAC099E09F92A9D37FCED4E87545FAFCA3728E1D3576F11EB573"""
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
