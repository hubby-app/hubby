<p align="center"><a href="https://hubby.rovex.cc/?from=github"><img src="docs/banner-en.png" alt="Hubby" width="880"></a></p>

<p align="center">
<a href="https://hubby.rovex.cc/?from=github"><img src="https://img.shields.io/badge/Open%20in%20browser-7c5cff?style=for-the-badge" alt="Open in browser"></a>
<a href="https://hubby.rovex.cc/Hubby.exe"><img src="https://img.shields.io/badge/Windows-e8447a?style=for-the-badge" alt="Windows"></a>
<a href="https://hubby.rovex.cc/Hubby.apk"><img src="https://img.shields.io/badge/Android-ff8a4c?style=for-the-badge" alt="Android"></a>
<a href="https://t.me/HubbyRemindBot"><img src="https://img.shields.io/badge/Telegram-2aabee?style=for-the-badge" alt="Telegram"></a>
</p>

<p align="center"><a href="README.ru.md">Русский</a></p>

Hubby reminds you about the anniversary, the milk and the school run, and can ask again until it is done. It is free and speaks English, Русский, Українська, Türkçe, Azərbaycanca and ქართული.

![Hubby on a computer](docs/home-en.png)

## What it does

- **For two.** Send your wife a code. She sees when you are busy and gives you tasks, without an account of her own.
- **Say it.** "Remind me on Friday at seven to buy flowers" becomes a reminder with a date and time.
- **Important dates.** Two weeks before: think of a present. Three days before: flowers. On the day: congratulate.
- **Telegram bot.** Tasks by text or voice, reminders in the chat, a plan for the day every morning.
- **Surprises stay secret.** Your own tasks about your wife show up for her only as "Busy".

![Hubby on a phone](docs/phones-en.png)

<details>
<summary>What the wife sees</summary>

![The page for the partner](docs/two-en.png)

</details>

## Install

| Where | How |
|---|---|
| **Browser** | Open [hubby.rovex.cc](https://hubby.rovex.cc/?from=github) |
| **Windows 10 and 11** | [Hubby.exe](https://hubby.rovex.cc/Hubby.exe), one file, no installer |
| **Android 7 and newer** | [Hubby.apk](https://hubby.rovex.cc/Hubby.apk) |
| **Telegram** | [@HubbyRemindBot](https://t.me/HubbyRemindBot) |

Windows and Android may warn about an app they do not know yet. The code of both apps is here, so you can see what they do. Updates are signed, and an app does not install one with a wrong signature.

## What is in this repository

| Folder | Contents |
|---|---|
| [`windows/`](windows) | The Windows app: C#, .NET Framework 4.8, WebView2 |
| [`android/`](android) | The Android app: Java, no third-party libraries |

Both apps show the Hubby website and add what a browser cannot do: a tray icon, reminders over other windows, alarms while the app is closed. The code of the server and the bot is not published.

<details>
<summary>Build the Windows app</summary>

You need the .NET SDK on Windows.

```
cd windows
dotnet build -c Release
```

The result is `bin/Release/net48/Hubby.exe`.

</details>

## Privacy

No ads and no advertising trackers. Speech is recognised by Cloudflare, with Deepgram as a reserve. [Full privacy policy](https://hubby.rovex.cc/privacy.html).

## Questions and ideas

Open an [issue](https://github.com/hubby-app/hubby/issues). Corrections to the translations are especially welcome.

Made by [Ridikxs](https://github.com/Ridikxs) and [RoNi](https://github.com/justtroni).
