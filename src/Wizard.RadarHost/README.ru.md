﻿<!-- layer: doc | responsibility: host documentation -->
# Wizard.RadarHost — сканер + радар

Windows-утилита для Space Station 14: опрашивает выбранный игровой сервер (`/status` + `/info`), поднимает реальный клиент с читом в режиме ghost-радара, склеивает данные и шлёт дайджест в Discord.

**Тест v1:** MiniStation — `ss14://ss14.ministation.ru:1214`

Это **не** UI игрового Wizard Launcher. Отдельный exe, который переиспользует Core лаунчера (логин, профили, VPN/прокси, сессии).

## Что делает

| Часть | Поведение |
|-------|-----------|
| Сканер | Раз в N секунд опрашивает серверы из `config/radarhost.json` |
| Аккаунты | Форма входа (wizard auth). В v1 — 1 аккаунт на сервер |
| Выход | Прямой IP, SOCKS5 или VPN-ссылка (vless/vmess/…) |
| Радар | Клиент SS14 + отдельная DLL **`Wizard.Cheats.Radar`** → `ghost` → POST сущностей на локальный API |
| Discord | Опциональный webhook: статус сервера + список сущностей |

Локальный API (по умолчанию `http://127.0.0.1:8792`): `/health`, `/servers`, `/radar`, `POST /radar/ingest` (Bearer-токен).

Ингест радара — **отдельный чит** (`wizard-radar`), в Melee его нет.

## Требования

- Windows 10/11 (ПК или Windows VPS)
- `Wizard.Cheats.Radar.dll` (+ `.cheat.json`) в `%LOCALAPPDATA%\WizardLauncher\cheats\` (из zip `cheats\` копируется при старте)
- .NET 10 **или** self-contained zip из Releases (SDK не нужен)

## Быстрый старт (Release zip)

1. Скачай ассет релиза `Wizard.RadarHost-win-x64.zip`
2. Распакуй в любую папку
3. При необходимости пропиши `discord_webhook_url` в `config\radarhost.json`
4. Запусти `Wizard.RadarHost.exe`
5. **Add+Login** → egress → выбери профиль → **Start radar**

Headless:

```bat
Wizard.RadarHost.exe --headless --profile {guid-профиля}
```

## Запуск из исходников

```bat
dotnet run --project src/Wizard.RadarHost
```

Данные/логи: `%LOCALAPPDATA%\WizardRadarHost\`

## Конфиг

См. [`config/radarhost.json`](config/radarhost.json). MiniStation уже прописан; позже можно добавить другие `servers[]`.

## Замечания

- Радар требует Windows-клиент игры (чистый Linux VPS без Windows не потянет радар).
- API по умолчанию на loopback; наружу — только через reverse proxy + TLS.
- Не коммить реальные Discord webhook / токены.
