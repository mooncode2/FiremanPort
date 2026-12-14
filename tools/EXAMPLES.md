# Примеры использования port_magma.py

## Fireman (Unity 5.5.1)
```bash
python3 tools/port_magma.py \
  /home/mooncode2/fireman-1-0-9.apk \
  dist/linux-x86_64 \
  dist/ports/fireman \
  --width 1280 --height 720
```

## Bubble Blast Adventure (Unity 5.3.8)
```bash
python3 tools/port_magma.py \
  "/home/mooncode2/Magma/Bubble+Blast+Adventure_1.0.4_APKPure.apk" \
  dist/linux-x86_64 \
  dist/ports/bba
```

## DaFox (Unity 4.5.5)
Требует отдельный Unity 4.x Linux player, доступный по [ссылке Unity Archive](https://unity3d.com/get-unity/download/archive).

```bash
# Скачать Unity 4.x Linux player (пример)
# tar -xf unity4.6.9-linux-player-x86_64.tar.gz -C /tmp/unity4-runtime/

python3 tools/port_magma.py \
  /path/to/dafox-1-0-3.apk \
  /tmp/unity4-runtime/unity \
  dist/ports/dafox \
  --width 1024 --height 600
```

## Параметры

| Параметр | Описание |
|---|---|
| `apk` | Путь к Android APK |
| `runtime` | Unity Linux player (.x86_64) или его каталог |
| `output` | Каталог для результата (должен быть новым!) |
| `--width` | Ширина окна (по умолчанию: 960) |
| `--height` | Высота окна (по умолчанию: 540) |
| `--dotnet` | Путь к dotnet (по умолчанию: `$HOME/.dotnet/dotnet`) |

## Требования

- Python 3 с пакетами: `UnityPy==1.25.4`, `lz4`
- .NET SDK 10
- Unity 5.3.8p2 Linux player (или 4.x для Unity 4.x портов)
- APK с Unity Mono-сборками (не IL2CPP!)