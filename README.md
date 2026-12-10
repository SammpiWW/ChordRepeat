# ChordRepeat

Фоновая утилита для Windows. Пока зажаты две или больше печатных клавиш, она повторяет символы в порядке нажатия. Например, если зажать `h`, а затем `a`, получится `hahahaha…`. Когда остаётся одна клавиша, действует обычный автоповтор Windows.

## Запуск

Скачайте и откройте `ChordRepeat.exe`. Утилита работает без окна и значка в трее. Остановить её можно через Диспетчер задач или командой `Stop-Process -Name ChordRepeat` в PowerShell.

Для автозапуска нажмите `Win + R`, введите `shell:startup` и поместите в открывшуюся папку ярлык на `ChordRepeat.exe`.

## Сборка

В PowerShell из папки проекта выполните:

```powershell
& "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /target:winexe /optimize+ /out:ChordRepeat.exe ChordRepeat.cs
```
