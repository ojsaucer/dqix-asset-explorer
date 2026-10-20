' Hidden entry point. The script shows errors and writes run-specific diagnostics.
' Never guess the newest log or automatically export private diagnostics.
Option Explicit
Dim shell, fso, here, command, result, summaryPath, summary, stream
Set shell = CreateObject("WScript.Shell")
Set fso = CreateObject("Scripting.FileSystemObject")
here = fso.GetParentFolderName(WScript.ScriptFullName)
summaryPath = fso.BuildPath(fso.GetSpecialFolder(2), fso.GetTempName())
Dim symbolArgs
symbolArgs = ""
If fso.FolderExists(here & "\SYMBOL_LIBRARY_CANDIDATE_BANKS_20261016_J") Then
    symbolArgs = " -SymbolPackageRelative ""SYMBOL_LIBRARY_CANDIDATE_BANKS_20261016_J""" & _
        " -SymbolManifestSHA256 ""66FB16A8C417E37A8F87673DB8F139B29906C7F4D10BC17D0DD26502F56AF96A"""
End If
command = "powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File """ & here & "\Start-DqixTextureViewer.ps1""" & _
    " -FailureSummaryPath """ & summaryPath & """" & symbolArgs
result = shell.Run(command, 0, True)
If result <> 0 Then
    If fso.FileExists(summaryPath) Then
        ' Show the exact summary only if the managed error UI could not be shown.
        ' The handshake is not a diagnostic export; no stale-log inference.
        If Not fso.FileExists(summaryPath & ".shown") Then
            Set stream = fso.OpenTextFile(summaryPath, 1, False, -1)
            summary = stream.ReadAll
            stream.Close
            MsgBox summary, vbExclamation, "DQIX viewer"
        End If
    Else
        MsgBox "DQIX viewer exited with code " & result & "." & vbCrLf & _
            "No startup summary was received. Run this command in PowerShell to see the cause:" & vbCrLf & _
            "powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File """ & here & "\Start-DqixTextureViewer.ps1""", _
            vbExclamation, "DQIX viewer"
    End If
End If
If fso.FileExists(summaryPath) Then fso.DeleteFile summaryPath
If fso.FileExists(summaryPath & ".shown") Then fso.DeleteFile summaryPath & ".shown"
