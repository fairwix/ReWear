# Auth и Notification

Сервисы запускаются независимо. Auth слушает порт 8081, Notification — 8082. Каждый при старте создаёт таблицы из своего `schema.sql`. Для базовой проверки нужны только эти сервисы и PostgreSQL.

## Проверить одной командой

Из корня репозитория на macOS или Linux запустите от обычного пользователя:

```sh
./scripts/test-go.sh
```

Нужны Go 1.26.12 или исправленная версия ветки 1.27 (от 1.27.5), компилятор C для `-race`, OpenSSL, curl и PostgreSQL 14+ с командами `initdb`, `createdb` и `pg_ctl` в PATH. Скрипт создаёт временный кластер на отдельном Unix-сокете, две БД и ключи, запускает оба сервиса на 18081 и 18082. При выходе он останавливает процессы и удаляет временные данные.

[Сквозной тест](../tests/services_test.go) проверяет регистрацию, повторный email, роли, вход, блокировку, доступ к истории, доставку и восстановление WebSocket, параллельные события и дубли. Для быстрых проверок без БД есть `go test ./...`, при этом сквозной тест пропускается.

Чтобы проверить и AMQP, запустите отдельный пустой экземпляр RabbitMQ и передайте его URL, включая реквизиты доступа, через переменную `REWEAR_TEST_RABBITMQ_URL` при запуске `./scripts/test-go.sh`. Этот тест проверяет сохранение уведомления, повторную доставку и попадание повреждённого сообщения в `notifications.dead`.

## Запустить для разработки

Локальная сборка выбирает Go 1.27.5 через `toolchain`. Docker использует ветку Go 1.26 с минимальной версией 1.26.12. Проверить модули и исходники можно командами `go mod verify`, `go vet ./...` и `govulncheck ./...`. Для проверки конкретного развёртывания используйте `govulncheck -mode binary` с путём к файлу `/service`, скопированному из соответствующего контейнера.

Ключи Cart и Order должны отличаться и содержать не менее 32 байт каждый. Скрипт настройки создаёт их автоматически. Размер события ограничен 64 КиБ. Notification проверяет поля каждого типа события по схеме v1 и сохраняет только её поля. Лишние поля приводят к HTTP 422 для внутреннего API или отправке в очередь `notifications.dead` для RabbitMQ.

На пользователя допускается до восьми одновременных соединений с хабом. Размер входящего сообщения ограничен 8 КиБ. После рукопожатия клиент один раз вызывает `Resume` в течение 15 секунд. Для нового восстановления необходимо переподключиться.

```sh
./scripts/setup-go.sh
docker compose --env-file .local-go/services.env -f compose.go.yaml up -d --build
curl -f http://127.0.0.1:8081/health/ready
curl -f http://127.0.0.1:8082/health/ready
```

Скрипт сохраняет ключи и пароли в игнорируемой папке `.local-go`. Не пересылайте её вместе с кодом. Проверка `/health/live` показывает, что процесс работает, а `/health/ready` проверяет и подключение к БД. Команда `docker compose --env-file .local-go/services.env -f compose.go.yaml down` оставляет данные в томах.

Без Docker создайте две разные базы, выполните setup и запустите в отдельных терминалах, подставив свои строки подключения:

```sh
DATABASE_URL='postgres://localhost/auth_db' JWT_PRIVATE_KEY_FILE=.local-go/private.pem go run ./AuthService
```

```sh
set -a
. ./.local-go/services.env
set +a
DATABASE_URL='postgres://localhost/notification_db' JWT_PUBLIC_KEY_FILE=.local-go/public.pem go run ./NotificationService
```

## Войти и получить первое уведомление

Для примера нужны curl и jq. Регистрация всегда создаёт customer. Email приводится к нижнему регистру, пароль должен занимать 8–72 байта. После пяти неверных попыток вход блокируется на 15 минут.

```sh
auth=http://127.0.0.1:8081/api/auth
notify=http://127.0.0.1:8082
body='{"email":"alex@example.org","password":"local-demo-password"}'
curl -sS -H 'Content-Type: application/json' -d "$body" "$auth/register"
token=$(curl -fsS -H 'Content-Type: application/json' -d "$body" "$auth/login" | jq -r .access_token)
user=$(curl -fsS -H "Authorization: Bearer $token" "$auth/me" | jq -r .id)

. ./.local-go/services.env
curl -sS -H "X-Service-Key: $CART_SERVICE_KEY" -H 'Content-Type: application/json' \
  -d "{
    \"event_id\":\"8412f556-c95a-4e43-84cf-7c1d7177273a\",
    \"event_type\":\"CartItemAdded\",
    \"schema_version\":1,
    \"occurred_at\":\"2026-11-06T12:00:00Z\",
    \"user_id\":\"$user\",
    \"aggregate_id\":\"95e8403c-6923-4628-b3e3-092070ebdaa6\",
    \"payload\":{\"product_id\":\"038d2966-145b-4078-b29c-f1cb5f2fdff1\"}
  }" "$notify/internal/events"

curl -fsS -H "Authorization: Bearer $token" "$notify/api/notifications?page=1&page_size=20" | jq
```

Первая отправка возвращает 201, повтор с тем же event_id — 200 и `{"created":false}`. Для нового события нужен новый UUID. История идёт от новых записей к старым. Размер страницы от 1 до 100. Поле last_sent_at показывает последнюю успешную запись в WebSocket. Пока клиент не подключался, значение равно null.

## Администратор и JWT

Для создания первого admin задайте ADMIN_EMAIL и ADMIN_PASSWORD в окружении и выполните:

```sh
docker compose --env-file .local-go/services.env -f compose.go.yaml run --rm -e ADMIN_EMAIL -e ADMIN_PASSWORD auth create-admin
```

При локальном запуске используйте `go run ./AuthService create-admin` с DATABASE_URL и теми же переменными. Существующая учётная запись не меняет роль.

Для Catalog и других API используйте `.local-go/public.pem`, алгоритм RS256, issuer `rewear-auth`, audience `rewear-api`, sub с UUID пользователя и role со значением customer или admin. В ASP.NET Core при отключённом MapInboundClaims задайте RoleClaimType равным `role`. Приватный ключ нужен только Auth. Выданный JWT действует до exp, максимум 15 минут.

## Продление сессии

При успешном входе Auth отправляет JWT в JSON и отдельный refresh-токен в cookie `rewear_refresh`. Cookie ограничена текущим хостом и путём `/api/auth/`. Установлены `HttpOnly` и `SameSite=Strict`. За пределами локального HTTP на localhost и loopback установлен `Secure`. Для развёртывания используйте HTTPS, WSS и один источник для магазина и API. Шлюз должен сохранять исходный Host. Обработчики POST проверяют источник через `http.CrossOriginProtection`.

Клиент вызывает `POST /api/auth/refresh` без тела и без JWT. Браузер передаёт cookie. При успехе ответ содержит новый JWT, его срок в секундах и профиль пользователя. Обновлённая cookie действует до первоначальной границы в семь дней. Повторное использование старого токена отзывает эту сессию. Клиенту следует сериализовать обновления между вкладками и повторять запрос к API только один раз после ответа 401.

`POST /api/auth/logout` отзывает сессию устройства и очищает cookie. После ответа 204 клиент удаляет JWT из памяти и закрывает соединение. Если выход не удалось подтвердить, интерфейс сообщает об этом. Удалённая сессия больше не выдаёт новые JWT. Уже выданные JWT остаются действительными до exp.

При запуске Auth создаёт таблицы `refresh_sessions` и `refresh_tokens` в существующей базе без удаления пользователей. Первое продление становится доступным после нового входа. При следующих входах Auth удаляет истёкшие сессии порциями до 32 записей вместе со связанными хешами.

## WebSocket и RabbitMQ

Используйте клиент SignalR с JSON, `skipNegotiation: true`, `HttpTransportType.WebSockets` и `accessTokenFactory`. Адрес хаба — `/hubs/notifications` на том же origin через прокси. При прямом подключении из Node.js укажите полный URL сервиса. После старта или переподключения вызовите `Resume(after_sequence)`, при первом входе передайте 0. Обработав `NotificationCreated`, сохраните курсор отдельно для пользователя и вызовите `Ack(sequence)`. При обновлении JWT клиент переподключается с новым токеном и продолжает доставку с сохранённого курсора. Сейчас предусмотрена одна реплика Notification.

При заданном `RABBITMQ_URL` Notification подписывается на `notifications.events` в обменнике `shop.events`. Docker Compose поднимает брокер и передаёт URL сервису. Для подключения существующего брокера задайте URL в окружении Notification.

Consumer подтверждает доставку после сохранения или распознавания дубля. Некорректные события уходят в `notifications.dead`. При сбое БД consumer закрывает соединение и повторяет подключение с задержкой, поэтому брокер возвращает неподтверждённое событие в очередь. [Поля событий и ключи маршрутизации](report.md#44-события-и-outbox-без-polling).

Внутренний `POST /internal/events` остаётся доступен для локальной проверки. Держите его за пределами публичных маршрутов Gateway. Ключ Cart разрешает события корзины, ключ Order — события заказа.
