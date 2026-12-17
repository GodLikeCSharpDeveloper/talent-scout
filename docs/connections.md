# Подключения аккаунтов

Настройки → Connected accounts → Connect LinkedIn / Connect Calendly. Можно подключить несколько аккаунтов и выбрать отправителя LinkedIn и календарь в каждой кампании. Подключения принадлежат кабинету пользователя, вошедшего через LinkedIn.

## Configuration groups

| Purpose | .NET section | Environment variables | Where to get the values |
| --- | --- | --- | --- |
| Sign in to TalentScout with LinkedIn | `LinkedInAuth` | `LINKEDIN_AUTH_CLIENT_ID`, `LINKEDIN_AUTH_CLIENT_SECRET` | LinkedIn Developers → your app → Auth |
| LinkedIn searches, invitations and messages | `UnipileLinkedIn` | `UNIPILE_LINKEDIN_BASE_URL`, `UNIPILE_LINKEDIN_API_KEY` | Unipile dashboard → DSN and access token |
| Authenticate Unipile webhooks | `UnipileLinkedIn` | `UNIPILE_LINKEDIN_WEBHOOK_SECRET` | Generate a random secret of at least 32 characters |
| LinkedIn outreach behavior | `UnipileLinkedIn` | `UNIPILE_LINKEDIN_USE_INMAIL`, `UNIPILE_LINKEDIN_TEST_PROFILE_IDENTIFIER` | Application settings; fixed test profile is Development-only |
| Connect a Calendly account | `Calendly` | `CALENDLY_AUTH_CLIENT_ID`, `CALENDLY_AUTH_CLIENT_SECRET` | Calendly OAuth application |
| Verify Calendly webhooks | `Calendly` | `CALENDLY_WEBHOOK_SIGNING_KEY` | Calendly OAuth application's webhook signing key |
| Public address of this backend | `PublicApi` | `API_PUBLIC_URL` | Your HTTPS API domain or current ngrok address |

Compose maps the names in `.env` to these .NET sections. For a direct `dotnet run`, configure the sections through User Secrets or environment variables such as `LinkedInAuth__ClientId`, `UnipileLinkedIn__ApiKey`, `Calendly__ClientId` and `PublicApi__BaseUrl`. `.env` is not loaded automatically by `dotnet run`.

## Вход и обязательное подключение Unipile

1. `POST /api/auth/linkedin/start` → Sign In with LinkedIn (OpenID Connect) → `GET /api/auth/callback/linkedin` → `POST /api/auth/session/exchange` (PKCE) выдаёт session token. Ответ содержит `linkedInConnected` / `linkedInConnectionRequired`.
2. Пока у пользователя нет LinkedIn-подключения Unipile (любой статус, кроме `Disconnected`; `NeedsReconnect` при сбое провайдера кабинет не блокирует), все запросы с Bearer-сессией отклоняются `403` с `code: "linkedin_connection_required"`. Доступны только `/api/auth/*`, `GET /api/connections`, `POST /api/connections/linkedin/connect` и `POST /api/realtime/ticket`.
3. UI сразу после входа запускает `POST /api/connections/linkedin/connect` (Hosted Auth Unipile). После callback Unipile кабинет открывается. Если аккаунт позже отключён, гейт снова требует переподключения.

Настройки LinkedIn OpenID-приложения, `API_PUBLIC_URL` и Unipile проверяются непосредственно при запуске входа. Если их не хватает, сервер возвращает понятную ошибку. Режим `X-Api-Key` (`ALLOW_LEGACY_API_KEY=true`) — только для разработки, гейт на него не распространяется.

## Однократная настройка приложения

В `.env` остаются **реквизиты приложения**, а не персональные реквизиты рекрутеров:

```dotenv
API_PUBLIC_URL=https://your-public-api.example
LINKEDIN_AUTH_CLIENT_ID=<Client ID приложения LinkedIn с продуктом Sign In with LinkedIn using OpenID Connect>
LINKEDIN_AUTH_CLIENT_SECRET=<Client Secret>
UNIPILE_LINKEDIN_BASE_URL=https://your-unipile-dsn.example:15444
UNIPILE_LINKEDIN_API_KEY=<ключ приложения Unipile>
UNIPILE_LINKEDIN_WEBHOOK_SECRET=<отдельный случайный секрет минимум 32 символа>
CALENDLY_AUTH_CLIENT_ID=<OAuth client ID>
CALENDLY_AUTH_CLIENT_SECRET=<OAuth client secret>
CALENDLY_WEBHOOK_SIGNING_KEY=<webhook signing key OAuth-приложения Calendly>
```

В LinkedIn Developer Portal добавить redirect URL `https://your-public-api.example/api/auth/callback/linkedin`, scopes `openid profile email`.

В Calendly создать OAuth-приложение с redirect URI:

```text
https://your-public-api.example/api/connections/callback/calendly
```

Разрешения: `users:read scheduled_events:read webhooks:read webhooks:write`. Чтение подписок запрашивается явно через `webhooks:read`. Для локального API подходит текущий HTTPS-адрес ngrok, направленный на порт 5262. После смены адреса обновить `API_PUBLIC_URL` и redirect URI в Calendly, перезапустить API и переподключить Calendly, чтобы зарегистрировать webhook на новом URL. В UI API address может оставаться `http://localhost:5262`.

`LINKEDIN_ACCOUNT_ID`, `SCHEDULING_API_KEY`, `SCHEDULING_WEBHOOK_URL`, `LINKEDIN_WEBHOOK_URL` и `INTERVIEW_URL` больше не нужны. Webhook URL вычисляются из `API_PUBLIC_URL`. Ссылка бронирования задаётся в кампании или берётся из профиля подключённого Calendly.

## Потоки подключения

* LinkedIn (Unipile): защищённый запрос к бэку создаёт временную Hosted Auth ссылку Unipile. Отдельная вкладка провайдера проводит вход. Notify callback `POST /api/connections/callback/unipile?ticket=...&key=...` получает `status`, `account_id`, `name`. Бэк проверяет одноразовый ticket, секретный key (он передаётся только Unipile и не возвращается в UI, поэтому пользователь не может сам подставить чужой `account_id`), соответствие name и реальный аккаунт через серверный API Unipile, затем сохраняет связь. Регистрация Unipile пользователю не нужна.
* Calendly: отдельная вкладка OAuth, одноразовый state и PKCE S256. `GET /api/connections/callback/calendly` обменивает код на токены на сервере, получает профиль и регистрирует `invitee.created`. Access и refresh токены зашифрованы в БД, не возвращаются UI. Single-use refresh сериализован PostgreSQL advisory lock; новые токены сохраняются вместе. При отказе или неоднозначном результате refresh старые токены очищаются, аккаунт требует переподключения.
* Расширение запускает Chrome Identity Web Auth Flow. После сохранения на бэке callback перенаправляет на проверенный `https://<extension-id>.chromiumapp.org/connections-complete` с одноразовым state и результатом; окно входа закрывается, кабинет обновляется. Calendly redirect URI остаётся адресом API, токены расширению не передаются. Unipile success redirect ожидает сохранения notify webhook перед возвратом. В UI подключение также обновляется через SignalR или периодический refetch. Состояния: Connected, Disconnected, NeedsReconnect, WebhookError. Ошибка регистрации webhook не отображается как готовое подключение.

Unipile подписки messaging/users/account_status охватывают текущие и будущие аккаунты приложения. Входящие события принимаются только для аккаунтов, привязанных к кабинету. Account-status webhook обновляет состояние соответствующего подключения. Ограничения и паузы отправки также принадлежат конкретному аккаунту.

Отключение в UI запрещает отправку через это подключение и удаляет сохранённые токены Calendly. Оно не удаляет внешний аккаунт Unipile и подписки других приложений. История сообщений сохраняется.

## Хранение и совместимость

`IntegrationConnections`: provider/external ID с уникальным индексом, имя, состояние и зашифрованные OAuth-токены. `IntegrationLogins`: хеш одноразового ticket, срок действия 15 минут, зашифрованный verifier (PKCE для Calendly, ключ callback для Unipile) и факт использования. Сырые ticket в БД не сохраняются. Просроченные записи очищаются при начале следующего подключения.

`Campaign.LinkedInConnectionId` и `Campaign.CalendlyConnectionId` задают аккаунты кампании. При единственном подключении оно выбирается автоматически. Существующую переписку нельзя переключить на другого отправителя. Calendly нельзя сменить после подготовки персональной ссылки. Вебхук бронирования проверяет подпись, персональный токен и принадлежность встречи выбранному пользователю Calendly.

Миграция `AddIntegrationConnections` восстанавливает уже использованные LinkedIn ID из сохранённых диалогов и связывает кампании, если отправитель однозначен. Аккаунты без истории подключаются через UI.

Compose сохраняет ключи ASP.NET Data Protection в `integration-keys`. При резервном копировании сохранять и БД, и этот volume. Несколько API-инстансов должны использовать одно хранилище ключей и одинаковый application name. Потеря ключей потребует повторного подключения Calendly.

Проверки используют тестовый PostgreSQL и локальные HTTP-ответы по документации провайдеров. Реальный вход пользователя и реальные OAuth-реквизиты проверяются отдельно после настройки приложения.

Источники: [Unipile Hosted Auth](https://developer.unipile.com/docs/hosted-auth), [Calendly OAuth/PKCE](https://developer.calendly.com/docs/authentication/creating-an-oauth-app), [Calendly refresh rotation](https://developer.calendly.com/docs/authentication/refresh-token-rotation-guide).

После обновления manifest нужно перезагрузить расширение: добавлено разрешение `identity`. Миграция `AddExtensionLoginReturn` сохраняет разрешённый return URL конкретной попытки входа и текст ошибки подключения. Ошибки Calendly показывают путь API, HTTP-код и сообщение провайдера; отказ webhook не выдаётся за успешный вход.

## Администрирование

Админка (`/api/admin`, раздел «Администрирование» в расширении) не связана с LinkedIn. Администратор один, он задаётся в окружении сервера:

```
ADMIN_LOGIN=admin
ADMIN_PASSWORD_HASH=pbkdf2-sha256.600000.<соль>.<хэш>
```

Хэш создаёт сам сервер. Пароль вводится в консоль и нигде не сохраняется:

```
docker compose run --rm talentscout.api hash-password
```

Пароль должен быть не короче 12 символов. Хэш — PBKDF2-SHA256, 600 000 итераций, случайная соль; поля разделены точками, поэтому docker compose ничего в нём не подставляет. Вместо `ADMIN_PASSWORD_HASH` можно передать путь к файлу с хэшем в `ADMIN_PASSWORD_HASH_FILE` (например, Docker secret). Если `ADMIN_LOGIN` пуст, вход администратора выключен; если логин задан, а хэш неверного формата, сервер не запустится.

Вход — `POST /api/admin/login` с `{ login, password }`: не больше 5 попыток в минуту с одного IP, сессия живёт 8 часов и открывает только админку, без рабочего пространства рекрутера. При смене `ADMIN_LOGIN` старые сессии администратора перестают работать. При смене только пароля уже выданные сессии действуют до истечения.

Отключённый пользователь теряет все сессии, не может войти, а его кампании перестают обрабатываться фоновыми задачами, пока аккаунт снова не включат. Администратор может отключить чужое подключение LinkedIn или Calendly. Каждое действие попадает в журнал `AdminActions`.
