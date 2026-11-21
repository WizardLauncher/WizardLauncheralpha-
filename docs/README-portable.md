<!-- layer: doc | responsibility: human README shipped inside the portable zip -->
# Wizard Launcher (portable)

Кастомный лаунчер для **Space Station 14** — несколько аккаунтов, хабы, VPN/прокси и тёмный UI.

## Запуск

1. Распакуй архив целиком (папка должна содержать `WizardLauncher.exe` и `wwwroot/`).
2. Запусти `WizardLauncher.exe`.
3. Нужен [WebView2 Evergreen Runtime](https://developer.microsoft.com/microsoft-edge/webview2/).
4. Для VPN-режимов положи `sing-box.exe` рядом с лаунчером (или в PATH).

## Что внутри

| Путь | Зачем |
|------|--------|
| `WizardLauncher.exe` + `*.dll` | Само приложение и runtime (.NET рядом с exe) |
| `wwwroot/` | UI |
| `Assets/` | Иконки |
| `music/` | Локальная музыка |
| `local-servers/` | Локальные `Content.Server`: **`gub-corvax-ru`** (Corvax Gub) и **`wizards-vanilla`** (Wizards) — **slim**: server bins + engine Resources; огромный content `Resources/` и `client.zip` в GitHub zip не кладём |
| `LICENSE`, `README.md` | Лицензия и эта инструкция |

Если в `local-servers\<имя>\` лежит `Resources.MISSING.md` / `JOIN-NEEDS-CLIENT.md` — для полноценной локалки скопируй `Resources/` и `client.zip` из своей сборки форка (см. `local-servers/README.md` в исходниках).

Читы / опциональные DLL **не** входят в публичный zip.

### Патчер (Melee + Cypher)

Можно включить **несколько** DLL сразу. Папка читов — `cheats\` рядом с `WizardLauncher.exe` (портативно); если её нет, используется `%LOCALAPPDATA%\WizardLauncher\cheats\`. Для старых читов на Harmony положи `0Harmony.dll` в ту же папку. Master ON → выбрать DLL → Включить. Эталонный хеш информативный: запускается любой выбранный файл, даже если он изменился.

Сторонняя разработка плагинов/читов: см. исходники [`docs/plugin-api.md`](plugin-api.md) (контракт `IWizardPlugin`).

## Обновления

В **Настройки → Проверить обновления** лаунчер спрашивает GitHub `larpcoder1/WizardLauncheralpha-`. Кнопка **Обновить** скачивает zip релиза и подменяет файлы после перезапуска.

## Данные

Профили и кэш живут в `%LOCALAPPDATA%\WizardLauncher\` — не в папке portable.

## Помощь

- Исходники / issues: https://github.com/larpcoder1/WizardLauncheralpha-  
- Discord: приглашение публикуется в описании релиза / community channel кентов.
