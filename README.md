# Fireman — порт для Linux x86‑64

Готовая сборка запускается из графического сеанса X11 или Wayland с XWayland и OpenGL:

```sh
./dist/linux-x86_64/Fireman.sh
```

Управление: **←/→** — движение, **↑/↓** — угол струи, **W / пробел** — прыжок, **X / левый Ctrl** — вода, **Esc** — пауза. Меню управляется мышью.

## Структура

| Путь | Содержимое |
|---|---|
| `source/UnityProject/` | Восстановленный Unity-проект: сцены, префабы, скрипты и `Assets/` с игровыми ресурсами |
| `source/Recovered-CSharp/` | Отдельная копия восстановленных C#-исходников |
| `tools/` | Конвертер ресурсов, исходник патчера Mono и шаблон запуска |
| `dist/linux-x86_64/` | Готовая нативная сборка с каталогом `Fireman_Data/` |
| `docs/level-1-1.png` | Скриншот уровня 1‑1 из проверки на Linux |

Сцены, уровни, графика и звук взяты из iOS 1.0.4. Игровая логика восстановлена из Mono-сборок Android 1.0.9. В порте отключены реклама, покупки и Google Play Games.

## Автоматический порт других APK Magma

[`tools/port_magma.py`](tools/port_magma.py) собирает Linux x86‑64 из APK на **Unity 5.3.8 Mono**. В качестве шаблона подойдёт `dist/linux-x86_64` из этого репозитория. Из него берутся плеер и библиотеки движка; сцены, ассеты и игровой код берутся из переданного APK.

```sh
python3 -m pip install UnityPy==1.25.4 lz4
python3 tools/port_magma.py \
  "/path/to/Bubble Blast Adventure.apk" \
  dist/linux-x86_64 \
  dist/ports/bubble-blast-adventure
./dist/ports/bubble-blast-adventure/run.sh
```

Для сборки также нужен .NET SDK 10. По умолчанию окно открывается в **960×540**; изменить размер можно параметрами `--width` и `--height`. Каталог результата должен быть новым. Конвертер склеивает разделённые Unity-файлы, переводит GLES-шейдеры и ETC-текстуры, адаптирует JNI-обёртки Magma и включает мышь в меню с NGUI. Если распознан контроллер `PlayerInputs` из BBA, включаются стрелки, пробел и левый Ctrl.

Базовый конвертер не переносит сетевые и другие дополнения ручных портов. IL2CPP, отдельные split APK и другие версии Unity требуют отдельной сборки или адаптации. Для игры с собственным нативным плагином могут понадобиться дополнительные правки.

### Поддерживаемые версии Unity

| Unity | Формат | Статус |
|---|---|---|
| 5.3.8 Mono | `globalgamemanagers` + level файлы | ✅ Работает |
| 5.5.x Mono | Только level файлы | ✅ Работает |
| 4.x Mono | Только level файлы | ⚠️ Требует Unity 4.x плеер |
| IL2CPP | Нет | ❌ Не поддерживается |

### DaFox (Unity 4.5.5)

Игра **DaFox** использует Unity 4.5.5f1 и имеет структуру уровней вместо `globalgamemanagers`. Для порта нужен **Unity 4.x Linux player**, например `unity4-linux-player-x86_64.tar.gz`:

```sh
# Скачать Unity 4.x Linux плеер
wget -O unity4-player.tar.gz https://download.unity3d.com/download_unity/unity4.x/...

# Использовать как runtime
python3 tools/port_magma.py \
  /path/to/dafox.apk \
  unity4-player.tar.gz \
  dist/ports/dafox
```

Конвертер автоматически обнаружит Unity 4.x формат и применит нужные патчи к `AndroidPlugin.Core` и `PlayerInputs`.

Проверено на APK **Bubble Blast Adventure 1.0.4** и **Fireman 1.0.9**: оба порта запускаются, загружают первый уровень и принимают управление с клавиатуры.

## Повторная сборка Fireman из IPA

Понадобятся Python 3 с `UnityPy==1.25.4` и `lz4`, .NET SDK 10, IPA 1.0.4, APK 1.0.9 и каталог Unity 5.3.8p2 Linux x86‑64 с исполняемым файлом и соответствующим `*_Data/`.

```sh
python3 tools/build_linux.py \
  /path/to/Fireman-1.0.4.ipa \
  /path/to/Fireman-1.0.9.apk \
  /path/to/unity-5.3.8p2-linux-player \
  dist/linux-rebuilt
```

Выходной каталог должен быть новым. Исходные IPA и APK в репозиторий не входят.

## Права

Игра, её ресурсы и товарные знаки принадлежат Magma Mobile. Этот репозиторий не предоставляет прав на распространение оригинальных материалов или движка Unity.
