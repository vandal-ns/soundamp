# Сборки SoundAmp из main для Windows x64

Для [альфа-версии v0.2.0-alpha.1](https://github.com/vandal-ns/soundamp/releases/tag/v0.2.0-alpha.1) скачайте [общий плеер](https://github.com/vandal-ns/soundamp/releases/download/v0.2.0-alpha.1/SoundAmp.exe), [Звук](https://github.com/vandal-ns/soundamp/releases/download/v0.2.0-alpha.1/SoundAmp.Zvuk.exe) или [Яндекс Музыку](https://github.com/vandal-ns/soundamp/releases/download/v0.2.0-alpha.1/SoundAmp.Yandex.exe). Для них используйте [контрольные суммы релиза](https://github.com/vandal-ns/soundamp/releases/download/v0.2.0-alpha.1/SHA256SUMS.txt). Таблица ниже ведёт на текущие файлы ветки main.

Выберите один EXE. Для запуска нужны .NET Framework 4.8 и Microsoft Edge WebView2 Runtime. Распаковывать архив и устанавливать плеер не требуется.

| Файл | Как пользоваться |
| --- | --- |
| **[SoundAmp.exe](https://github.com/vandal-ns/soundamp/raw/refs/heads/main/downloads/windows-x64/SoundAmp.exe)** | Оба сервиса. Кнопка **ЗВ ▾** или **ЯМ ▾** переключает сервис и останавливает прежнее воспроизведение. |
| [SoundAmp.Zvuk.exe](https://github.com/vandal-ns/soundamp/raw/refs/heads/main/downloads/windows-x64/SoundAmp.Zvuk.exe) | Только Звук. Войдите в аккаунт и запустите трек или «Мой поток». |
| [SoundAmp.Yandex.exe](https://github.com/vandal-ns/soundamp/raw/refs/heads/main/downloads/windows-x64/SoundAmp.Yandex.exe) | Только Яндекс Музыка. Войдите на сайте, запустите музыку и нажмите **МИНИ**. |

Если GitHub открыл страницу файла, нажмите **Download raw file**. Для обновления выберите **Выход** в трее и замените прежний EXE. Профиль входа и настройки плеера сохранятся.

Кнопка **–** в главном окне сворачивает плеер в трей. Щёлкните по значку со спектроанализатором возле часов, чтобы вернуть окна. Правая кнопка мыши открывает меню управления музыкой. Кнопка **×** в главном окне завершает работу плеера.

Это текущие сборки из исходников. **Яндекс Музыка пока экспериментальная** в обеих версиях. Плейлисты, PL, текст с подсветкой и EQ проверены на локальной странице. [Возможности и ограничения](../../docs/KNOWN_ISSUES.md).

## Проверка файла

Сравните результат с соответствующей строкой [SHA256SUMS.txt](SHA256SUMS.txt). Для общей версии в папке загрузки выполните в PowerShell

```powershell
Get-FileHash -Algorithm SHA256 .\SoundAmp.exe
```

[Инструкция](../../README.md) · [План развития](../../ROADMAP.md) · [Предыдущий релиз со Звуком](https://github.com/vandal-ns/soundamp/releases/tag/v0.1.0-beta.1)
