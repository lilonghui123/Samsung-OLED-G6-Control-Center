; Samsung OLED G6 Control Center V1.0 安装脚本（Inno Setup 6）
#define AppName "Samsung OLED G6 Control Center"
#define AppVersion "1.0"
#define AppPublisher "Samsung OLED G6 Control Center"
#define AppExe "SamsungOLEDG6ControlCenter.exe"

[Setup]
AppId={{9E1B7C42-5A3D-4F18-9C2E-6D0A7B4E8F31}
AppName={#AppName}
AppVersion={#AppVersion}
AppVerName={#AppName} V{#AppVersion}
AppPublisher={#AppPublisher}
DefaultDirName=D:\Samsung OLED G6 Control Center
DefaultGroupName=Samsung OLED G6 Control Center
DisableProgramGroupPage=yes
OutputDir=..\dist
OutputBaseFilename=SamsungOLEDG6ControlCenter-v1.0-Setup
SetupIconFile=..\src\SamsungOLEDG6.App\Assets\app.ico
Compression=lzma2/max
SolidCompression=yes
WizardStyle=modern
PrivilegesRequired=admin
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
UninstallDisplayIcon={app}\{#AppExe}
ShowLanguageDialog=no

[Languages]
Name: "chinesesimplified"; MessagesFile: "compiler:Languages\ChineseSimplified.isl"

[Tasks]
Name: "desktopicon"; Description: "创建桌面快捷方式"; GroupDescription: "附加任务："; Flags: unchecked

[Files]
Source: "..\dist\SamsungOLEDG6-ControlCenter\{#AppExe}"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\docs\使用说明.md"; DestDir: "{app}\docs"; Flags: ignoreversion isreadme

[Icons]
Name: "{group}\Samsung OLED G6 Control Center"; Filename: "{app}\{#AppExe}"
Name: "{group}\使用说明"; Filename: "{app}\docs\使用说明.md"
Name: "{group}\卸载 Samsung OLED G6 Control Center"; Filename: "{uninstallexe}"
Name: "{autodesktop}\Samsung OLED G6 Control Center"; Filename: "{app}\{#AppExe}"; Tasks: desktopicon

[Run]
Filename: "{app}\{#AppExe}"; Description: "立即启动 Samsung OLED G6 Control Center"; Flags: nowait postinstall skipifsilent

[UninstallDelete]
Type: filesandordirs; Name: "{app}\docs"
