<p align="center"><a href="https://hubby.rovex.cc/?from=github"><img src="docs/banner-ru.png" alt="Hubby" width="880"></a></p>

<p align="center">
<a href="https://hubby.rovex.cc/?from=github"><img src="https://img.shields.io/badge/%D0%9E%D1%82%D0%BA%D1%80%D1%8B%D1%82%D1%8C%20%D1%81%D0%B0%D0%B9%D1%82-7c5cff?style=for-the-badge" alt="Открыть сайт"></a>
<a href="https://hubby.rovex.cc/Hubby.exe"><img src="https://img.shields.io/badge/Windows-e8447a?style=for-the-badge" alt="Windows"></a>
<a href="https://hubby.rovex.cc/Hubby.apk"><img src="https://img.shields.io/badge/Android-ff8a4c?style=for-the-badge" alt="Android"></a>
<a href="https://t.me/HubbyRemindBot"><img src="https://img.shields.io/badge/Telegram-2aabee?style=for-the-badge" alt="Telegram"></a>
</p>

<p align="center"><a href="README.md">English</a></p>

Hubby напомнит о годовщине, молоке и детях из школы, а если нужно, будет напоминать снова, пока дело не сделано. Бесплатно, на шести языках: русский, English, Українська, Türkçe, Azərbaycanca, ქართული.

![Hubby на компьютере](docs/home-ru.png)

## Что умеет

- **Режим для двоих.** Отправьте жене код. Она увидит, когда вы заняты, и сможет давать вам дела. Аккаунт ей не нужен.
- **Можно наговорить.** «Напомни в пятницу в семь купить цветы» превратится в напоминание с датой и временем.
- **Важные даты.** За две недели: придумать подарок. За три дня: цветы. В сам день: поздравить.
- **Бот в Telegram.** Дела текстом или голосом, напоминания в чат, план на день каждое утро.
- **Сюрпризы остаются сюрпризами.** Ваши дела о жене она видит только как «Занято».

![Hubby на телефоне](docs/phones-ru.png)

<details>
<summary>Что видит жена</summary>

![Страница для жены](docs/two-ru.png)

</details>

## Установка

| Где | Как |
|---|---|
| **Браузер** | Откройте [hubby.rovex.cc](https://hubby.rovex.cc/?from=github) |
| **Windows 10 и 11** | [Hubby.exe](https://hubby.rovex.cc/Hubby.exe), один файл, без установки |
| **Android 7 и новее** | [Hubby.apk](https://hubby.rovex.cc/Hubby.apk) |
| **Telegram** | [@HubbyRemindBot](https://t.me/HubbyRemindBot) |

Windows и Android могут предупредить о незнакомом приложении. Код обоих приложений лежит здесь, можно посмотреть, что они делают. Обновления подписаны: с неверной подписью приложение их не установит.

## Что в этом репозитории

| Папка | Содержимое |
|---|---|
| [`windows/`](windows) | Приложение для Windows: C#, .NET Framework 4.8, WebView2 |
| [`android/`](android) | Приложение для Android: Java, без сторонних библиотек |

Оба приложения показывают сайт Hubby и добавляют то, чего не умеет браузер: значок возле часов, напоминания поверх других окон, сигналы при закрытом приложении. Код сервера и бота не опубликован.

<details>
<summary>Собрать приложение для Windows</summary>

Нужен .NET SDK на Windows.

```
cd windows
dotnet build -c Release
```

Готовый файл: `bin/Release/net48/Hubby.exe`.

</details>

## Конфиденциальность

Нет рекламы и рекламных трекеров. Речь распознаёт Cloudflare, запасной сервис Deepgram. [Политика конфиденциальности](https://hubby.rovex.cc/privacy.html).

## Вопросы и идеи

Напишите в [Issues](https://github.com/hubby-app/hubby/issues). Особенно пригодятся поправки к переводам.

Авторы: [Ridikxs](https://github.com/Ridikxs) и [RoNi](https://github.com/justtroni).
