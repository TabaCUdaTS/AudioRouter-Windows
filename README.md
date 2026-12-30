# AudioRouter v1.3

KuKomidus & KomiKus Produções de Software Ltda.

## Português
Mixer e roteador de áudio por aplicativo para Windows 10/11 x64.

- Seleção de saída por aplicativo, volume, mudo e medidores de pico em tempo real.
- Perfis de saída locais e interface escura modernizada.
- Bandeja com notificação na primeira minimização de cada execução.
- Sem driver virtual, serviço ou privilégios de administrador.

Baixe a versão publicada em [Releases](https://github.com/TabaCUdaTS/AudioRouter-Windows/releases). Extraia o pacote e execute AudioRouter.exe. Alguns aplicativos precisam ser reabertos após a troca de saída. Não há roteamento individual por abas. Perfis não armazenam volume ou mudo.

## English
Per-application audio mixer and output router for Windows 10/11 x64.

- Per-app output selection, volume, mute and real-time peak meters.
- Local output profiles and redesigned dark interface.
- System tray with a notification on the first minimization of each run.
- No virtual driver, service or administrator privileges required.

Download the package from [Releases](https://github.com/TabaCUdaTS/AudioRouter-Windows/releases), extract it and run AudioRouter.exe. Some applications may need to be restarted after changing outputs. Individual browser-tab routing is not supported. Profiles do not store volume or mute.

## Build / Compilação
Requires .NET 10 SDK on Windows.

```powershell
dotnet build -c Release
dotnet publish -c Release -r win-x64 --self-contained true -o Publicacao
```

## Dependencies / Dependências
NAudio.Wasapi 2.2.1 (MIT), .NET and WPF. See `Licenses` for dependency notices. The bundled runtime notices are from the v1.2 package; verify against the runtime used when publishing a new binary.

References: [NAudio](https://github.com/naudio/NAudio), [EarTrumpet interop](https://github.com/File-New-Project/EarTrumpet/tree/master/EarTrumpet/Interop).
