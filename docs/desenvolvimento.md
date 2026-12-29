# Desenvolvimento

## Compilar

Requer o [SDK do .NET 10](https://dotnet.microsoft.com/download/dotnet/10.0). O programa pronto não precisa dele.

```powershell
dotnet test
dotnet run --project src\BudsBar
```

Para compilar, instalar em `%LOCALAPPDATA%\Programs\BudsBar` e criar o atalho no menu Iniciar:

```powershell
powershell -ExecutionPolicy Bypass -File .\install.ps1
```

`.\install.ps1 -Uninstall` remove o app, o atalho, a inicialização automática e as preferências.

| Pasta | Conteúdo |
| --- | --- |
| `src/BudsBar.Core` | Protocolo, conexão Bluetooth e estado dos fones, sem interface |
| `src/BudsBar` | Ícone, painel e preferências (WPF) |
| `tests/BudsBar.Tests` | Testes com pacotes gravados de fones reais |

## Protocolo

O controle usa um canal serial Bluetooth (RFCOMM), serviço `2e73a4ad-332d-41fc-90e2-16bef06523f2`. Cada pacote tem esta forma:

```
FD | tamanho e flags (16 bits, little-endian) | id | dados | CRC-16/XMODEM | DD
```

O tamanho ocupa os 10 bits baixos e conta id, dados e CRC. Os fones confirmam cada comando com `0x42`, exceto o equalizador adaptável (`0xDA`) e a ação de pinçar e segurar (`0x92`). Eles também esquecem o equalizador pessoal ao trocar de modo ou reiniciar, por isso o app o reenvia.

O canal aceita um só programa por PC. Quando o app da Samsung o ocupa, a conexão falha com `0x80072740`.

## Consumo

Medido num Ryzen 7 5700G com Windows 11, com os fones conectados:

| | Painel fechado | Painel aberto |
| --- | --- | --- |
| Memória privada | 21 MB | 32 MB |
| Processador (100% = um núcleo) | 0,01% | 9%, pela animação das ondas |
| Placa de vídeo | nada | nada |

O programa ocupa 173 MB em disco porque leva o .NET junto e não é compactado. Compactado ele teria 73 MB, mas usaria cerca de 85 MB a mais de memória.
