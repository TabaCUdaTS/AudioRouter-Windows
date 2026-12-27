
# 🎧 AudioRouter for Windows

![Version](https://img.shields.io/badge/version-1.2-brightgreen)
![Platform](https://img.shields.io/badge/platform-Windows-blue)
![Language](https://img.shields.io/badge/language-C%23-purple)
![Status](https://img.shields.io/badge/status-stable-green)

**Developed by KuKomidus & KomiKus**

---

## 🇧🇷 Português

### Sobre o projeto

AudioRouter é um aplicativo leve de gerenciamento e roteamento de áudio para Windows, desenvolvido com foco em desempenho, simplicidade e estabilidade.

Permite direcionar o áudio de diferentes aplicativos para dispositivos de saída distintos através de uma interface moderna e intuitiva.

### Funcionalidades

- Roteamento de áudio por aplicativo.
- Controle individual de volume.
- Controle de mudo.
- Medidores de intensidade sonora em tempo real.
- Identificação dos dispositivos de áudio.
- Criação e gerenciamento de perfis.
- Funcionamento na bandeja do sistema.
- Interface moderna em modo escuro.
- Baixo consumo de recursos.
- Sem necessidade de drivers de áudio virtuais.

### Compatibilidade

- Windows 10 (testado).
- Dispositivos de áudio USB.
- Caixas de som Bluetooth.
- Saídas HDMI.
- Dispositivos de áudio convencionais.

### Download

[Versões disponíveis](https://github.com/TabaCUdaTS/AudioRouter-Windows/releases)

### Compilação

O projeto foi desenvolvido em C# utilizando WPF e .NET.

Com o SDK do .NET compatível instalado, execute:

```powershell
dotnet restore
dotnet build -c Release
```

### Limitações conhecidas

O roteamento é realizado por aplicativo. Abas de navegadores que compartilham o mesmo processo de áudio não podem ser direcionadas individualmente.

Alguns aplicativos podem precisar ser reiniciados após a alteração da saída de áudio.

---

## 🇺🇸 English

### About

AudioRouter is a lightweight audio routing and management application for Windows, designed with performance, simplicity and stability in mind.

It allows users to route audio from different applications to separate output devices through a modern and intuitive interface.

### Features

- Per-application audio routing.
- Individual volume control.
- Mute control.
- Real-time audio level meters.
- Audio device detection.
- Custom audio profiles.
- System tray integration.
- Modern dark interface.
- Low resource usage.
- No virtual audio drivers required.

### Compatibility

- Windows 10 (tested).
- USB audio devices.
- Bluetooth speakers.
- HDMI audio outputs.
- Standard audio devices.

### Download

[Available releases](https://github.com/TabaCUdaTS/AudioRouter-Windows/releases)

### Build

Developed using C#, WPF and .NET.

Install the compatible .NET SDK and run:

```powershell
dotnet restore
dotnet build -c Release
```

### Known limitations

Audio routing is performed per application. Browser tabs sharing the same audio process cannot be routed independently.

Some applications may require a restart after changing their audio output device.

---

## 🤝 Feedback

Suggestions, bug reports and improvements are welcome through GitHub Issues.

## 👨‍💻 Credits

**KuKomidus & KomiKus Produções de Software Ltda.**

Developed with a focus on simplicity, performance and usability.

**AudioRouter — Your audio, your choice.**
