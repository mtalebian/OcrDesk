#define ProjectDir AddBackslash(SourcePath) + "..\OcrDesk"
#define PublishExitCode Exec("dotnet", "publish """ + ProjectDir + "\OcrDesk.csproj"" --configuration Release --runtime win-x64 --self-contained true", ProjectDir, 1, SW_HIDE)
#if PublishExitCode != 0
  #error dotnet publish failed. Ensure the .NET 10 SDK is installed and review the publish output.
#endif
#define MyAppName "OcrDesk"
#define MyAppVersion "1.0.0"
#define MyAppPublisher "OcrDesk"

[Setup]
AppId={{A85A7262-20A0-49EA-8A89-2A555D9C4859}
AppName={#MyAppName}
AppVersion={#MyAppVersion}
AppPublisher={#MyAppPublisher}
DefaultDirName={localappdata}\Programs\OcrDesk
DefaultGroupName={#MyAppName}
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
ArchitecturesAllowed=x64
ArchitecturesInstallIn64BitMode=x64
OutputDir=dist
OutputBaseFilename=OcrDesk-Setup-win-x64
UninstallDisplayIcon={app}\OcrDesk.exe
SetupIconFile=..\OcrDesk\Assets\OcrDesk.ico
Compression=lzma2
SolidCompression=yes
WizardStyle=modern
CloseApplications=yes
RestartApplications=no

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "desktopicon"; Description: "Create a desktop shortcut"; GroupDescription: "Additional shortcuts:"; Flags: unchecked

[Files]
Source: "..\OcrDesk\bin\Release\net10.0-windows10.0.26100.0\win-x64\publish\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{group}\OcrDesk"; Filename: "{app}\OcrDesk.exe"
Name: "{autodesktop}\OcrDesk"; Filename: "{app}\OcrDesk.exe"; Tasks: desktopicon

[Run]
Filename: "{app}\OcrDesk.exe"; Description: "Launch OcrDesk"; Flags: postinstall nowait skipifsilent







