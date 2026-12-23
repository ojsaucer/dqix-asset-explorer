@echo off
rem Launch through the hidden launcher so no console window stays open while the viewer runs.
start "" wscript.exe //nologo "%~dp0Open-DqixTextureViewer.vbs"
