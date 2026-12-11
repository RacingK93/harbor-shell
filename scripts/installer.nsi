Unicode true
!include "MUI2.nsh"
!include "x64.nsh"
!ifndef SHELL_VERSION
  !define SHELL_VERSION "1.0.0"
!endif
!ifndef SHELL_SOURCE
  !error "Define SHELL_SOURCE"
!endif
!ifndef SHELL_OUTPUT
  !error "Define SHELL_OUTPUT"
!endif
Name "Harbor Shell ${SHELL_VERSION}"
OutFile "${SHELL_OUTPUT}"
InstallDir "$LOCALAPPDATA\Programs\HarborShell"
InstallDirRegKey HKCU "Software\HarborShell" "InstallDir"
RequestExecutionLevel user
SetCompressor zlib
BrandingText "Harbor Shell · SSH 终端"
VIProductVersion "${SHELL_VERSION}.0"
VIAddVersionKey "ProductName" "Harbor Shell"
VIAddVersionKey "FileDescription" "Harbor Shell Windows 安装程序"
VIAddVersionKey "FileVersion" "${SHELL_VERSION}"
VIAddVersionKey "ProductVersion" "${SHELL_VERSION}"
VIAddVersionKey "LegalCopyright" "Copyright 2026 Harbor. MIT License."
!define MUI_ABORTWARNING
!define MUI_ICON "..\assets\icon.ico"
!define MUI_UNICON "..\assets\icon.ico"
!define MUI_FINISHPAGE_RUN "$INSTDIR\HarborShell.exe"
!define MUI_FINISHPAGE_RUN_TEXT "运行 Harbor Shell"
!insertmacro MUI_PAGE_WELCOME
!insertmacro MUI_PAGE_LICENSE "..\LICENSE"
!insertmacro MUI_PAGE_DIRECTORY
!insertmacro MUI_PAGE_INSTFILES
!insertmacro MUI_PAGE_FINISH
!insertmacro MUI_UNPAGE_CONFIRM
!insertmacro MUI_UNPAGE_INSTFILES
!insertmacro MUI_UNPAGE_FINISH
!insertmacro MUI_LANGUAGE "SimpChinese"
!insertmacro MUI_LANGUAGE "English"
Function .onInit
  ${IfNot} ${RunningX64}
    MessageBox MB_ICONSTOP "Harbor Shell requires 64-bit Windows."
    Abort
  ${EndIf}
FunctionEnd
Section "Harbor Shell"
  SetShellVarContext current
  SetOutPath "$INSTDIR"
  SetOverwrite on
  ClearErrors
  File /oname=HarborShell.exe "${SHELL_SOURCE}"
  IfErrors 0 +3
    MessageBox MB_ICONSTOP "Please close Harbor Shell and try installing again."
    Abort
  File "..\LICENSE"
  WriteUninstaller "$INSTDIR\Uninstall.exe"
  CreateDirectory "$SMPROGRAMS\Harbor Shell"
  CreateShortcut "$SMPROGRAMS\Harbor Shell\Harbor Shell.lnk" "$INSTDIR\HarborShell.exe"
  CreateShortcut "$SMPROGRAMS\Harbor Shell\卸载 Harbor Shell.lnk" "$INSTDIR\Uninstall.exe"
  WriteRegStr HKCU "Software\HarborShell" "InstallDir" "$INSTDIR"
  WriteRegStr HKCU "Software\Microsoft\Windows\CurrentVersion\Uninstall\HarborShell" "DisplayName" "Harbor Shell ${SHELL_VERSION}"
  WriteRegStr HKCU "Software\Microsoft\Windows\CurrentVersion\Uninstall\HarborShell" "DisplayVersion" "${SHELL_VERSION}"
  WriteRegStr HKCU "Software\Microsoft\Windows\CurrentVersion\Uninstall\HarborShell" "Publisher" "Harbor"
  WriteRegStr HKCU "Software\Microsoft\Windows\CurrentVersion\Uninstall\HarborShell" "DisplayIcon" "$INSTDIR\HarborShell.exe"
  WriteRegStr HKCU "Software\Microsoft\Windows\CurrentVersion\Uninstall\HarborShell" "InstallLocation" "$INSTDIR"
  WriteRegStr HKCU "Software\Microsoft\Windows\CurrentVersion\Uninstall\HarborShell" "UninstallString" '$\"$INSTDIR\Uninstall.exe$\"'
  WriteRegStr HKCU "Software\Microsoft\Windows\CurrentVersion\Uninstall\HarborShell" "QuietUninstallString" '$\"$INSTDIR\Uninstall.exe$\" /S'
  WriteRegStr HKCU "Software\Microsoft\Windows\CurrentVersion\Uninstall\HarborShell" "URLInfoAbout" "https://github.com/RacingK93/harbor-shell"
  WriteRegDWORD HKCU "Software\Microsoft\Windows\CurrentVersion\Uninstall\HarborShell" "NoModify" 1
  WriteRegDWORD HKCU "Software\Microsoft\Windows\CurrentVersion\Uninstall\HarborShell" "NoRepair" 1
SectionEnd
Section "Uninstall"
  SetShellVarContext current
  Delete "$INSTDIR\HarborShell.exe"
  Delete "$INSTDIR\LICENSE"
  Delete "$INSTDIR\Uninstall.exe"
  RMDir "$INSTDIR"
  Delete "$SMPROGRAMS\Harbor Shell\Harbor Shell.lnk"
  Delete "$SMPROGRAMS\Harbor Shell\卸载 Harbor Shell.lnk"
  RMDir "$SMPROGRAMS\Harbor Shell"
  DeleteRegKey HKCU "Software\Microsoft\Windows\CurrentVersion\Uninstall\HarborShell"
  DeleteRegKey HKCU "Software\HarborShell"
  ; Preserve %APPDATA%\harbor-shell user sessions and credentials.
SectionEnd
