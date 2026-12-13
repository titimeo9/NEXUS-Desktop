# NEXUS Desktop

**A modern Windows desktop application for system monitoring and PC management.**

NEXUS Desktop is a WPF application designed to bring useful PC management and monitoring tools together in one interface.

Created by **DJ TIM**.

## Features

- **System Dashboard** — Monitor CPU, RAM, GPU and storage.
- **Hardware Information** — View information about your computer.
- **Performance Monitoring** — Follow system usage with live charts.
- **Benchmark** — Run basic CPU, memory and disk tests.
- **App Launcher** — Find and launch installed applications.
- **File Manager** — Browse, organize and manage files.
- **NEXUS Cleaner** — Scan selected temporary files and caches.
- **Settings** — Customize the application theme and accent color.

## Screenshots

Screenshots will be added here.

## Download

Download the latest version from the [GitHub Releases](https://github.com/titimeo9/NEXUS-Desktop/releases) page.

Available packages will include:

- `NEXUS-Setup.exe` — Windows installer.
- `NEXUS-Desktop.exe` — Portable executable.

## Requirements

### To use NEXUS Desktop

- Windows 10 or Windows 11, 64-bit.

The distributed executable is published as a self-contained application.

### To build from source

- Windows 10 or Windows 11.
- .NET 10 SDK.
- Git.

## Build from source

Clone the repository:

```powershell
git clone https://github.com/titimeo9/NEXUS-Desktop.git
cd NEXUS-Desktop
```

Find the project file and build it:

```powershell
dotnet restore
dotnet build -c Release
```

Publish a standalone Windows executable:

```powershell
dotnet publish -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -o .\publish\win-x64
```

## Installation

1. Download `NEXUS-Setup.exe` from Releases.
2. Run the installer.
3. Follow the installation instructions.
4. Launch NEXUS Desktop.

## Open Source

NEXUS Desktop is an open-source project. Contributions, suggestions and bug reports are welcome.

- Report bugs through [GitHub Issues](https://github.com/titimeo9/NEXUS-Desktop/issues).
- Suggest improvements through GitHub.

## License

This project is distributed under the MIT License. See [LICENSE](LICENSE).

---

**NEXUS Desktop — Built for Windows.**
