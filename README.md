# SauceNAObot

SauceNAO bot is a Telegram bot that allows you to perform reverse image searches using the [SauceNAO](https://saucenao.com/) API.

Try it! [@SauceNAObot](https://t.me/SauceNAObot)

This bot was created by a third party to use SauceNAO on Telegram. The project has no affiliation with Xamayon (the creator of SauceNAO).

## Features

- **Reverse image search:** Send an image, GIF, video, or sticker in private chat, reply to media in groups with `/sauce` (or aliases / mention [@SauceNAObot](https://t.me/SauceNAObot)), or search directly from a public image URL.
- **Custom similarity threshold:** Optionally set a minimum similarity between `10` and `90` (default `55`).
- **Fallback search engines:** Offers Google Lens, Yandex, and SauceNAO web search links when no match is found or via `/temp`.
- **Personal inline search history:** Browse and search your past results inline across chats (`@SauceNAObot <query>`), with multi-word search across title, creator, characters, material, part, year, and source links. User searches are automatically pruned after **1 month**, and unreferenced cached results are pruned after **2 months**.
- **Anticheats (groups):** Group administrators can register game bots with `/anticheats` so members can't cheat by searching images sent, inline-posted, or forwarded from those bots (blocks both SauceNAO searches and `/temp`).
- **Multi-language support:** Built-in translations for `en`, `ar`, `es`, `fa`, `id`, `it`, `pt-BR`, `ru`, and `zh-Hans`.

## Commands & Usage

| Command | Scope | Description | Usage Examples |
| :--- | :--- | :--- | :--- |
| `/sauce` *(aliases: `/source`, `/snao`, `/search`, `/salsa`)* | Private & Groups | Search the source of an image, video, GIF, sticker, or direct public image URL. | `/sauce` *(reply to media or URL)*<br>`/sauce 70` *(similarity 10–90)*<br>`/sauce https://example.com/image.jpg`<br>`/sauce 40 https://example.com/image.jpg` |
| `/temp` | Private & Groups | Generate a temporary image link with Google Lens, Yandex, and SauceNAO buttons. | `/temp` *(reply to media)* |
| `/history` *(alias: `/historial`)* | Private | Browse, search, or clear your personal search history. | `/history`<br>`/history rem rezero`<br>`/history clear` |
| `/anticheats` *(alias: `/anticheat`)* | Group Admins | Block image searches from registered game bots in the current group. | `/anticheats add @GameBot`<br>`/anticheats add` *(reply to a bot message)*<br>`/anticheats remove @GameBot`<br>`/anticheats list`<br>`/anticheats clear` |
| `/apikeys` | Private | Add, inspect, or delete your SauceNAO API keys (private or shared public). | `/apikeys add <name> <key> [--public]`<br>`/apikeys list`<br>`/apikeys show <name>`<br>`/apikeys delete <name> [--force]` |
| `/setlang` *(aliases: `/setchatlang`, `/setlanguage`, `/setchatlanguage`)* | Private & Group Admins | Set the preferred language for your private chat or group. | `/setlang es`<br>`/setlang pt-BR`<br>`/setlang zh-Hans` |
| `/help` *(alias: `/ayuda`)* | Private & Groups | Show quick usage tips and support chat link. | `/help` |

### Tips

- In **private chat**, you can simply send or forward any photo, GIF, video, or sticker directly—no `/sauce` command needed.
- In **groups**, reply to a media message with `/sauce`, `sauce`, or mention `@SauceNAObot`.
- `/sauce` uses CLI-style argument order: `/sauce [similarity] [url]`. Similarity is clamped to `10–90` (default `55`).
- In **inline mode**, type `@SauceNAObot ` in any chat to browse your saved sauces, or `@SauceNAObot <keywords>` (e.g., `@SauceNAObot pixiv rem`) to filter them.

## Support me

Your contributions are used to pay for the bot's hosting and the shared account that we use to search for your sauces.

You can support this project through the following options:

- [Buy me a cookie](https://www.buymeacoffee.com/eptagone)
- **Toncoin:** [EQC3SWZxs_4ive2aD-njns1KnB4S2RUgaxDKJ7X44VA52SsY](ton://transfer/EQC3SWZxs_4ive2aD-njns1KnB4S2RUgaxDKJ7X44VA52SsY)

Note: Please be sure to confirm the amount you will donate. We don't make refunds.
