# ReWear — магазин винтажной одежды

Лабораторная №6: проектирование микросервисной архитектуры. **Шесть сервисов:** Catalog, Cart, Order, Notification, Auth и Image; своя PostgreSQL у каждого. Order — оркестратор покупки. Роли customer/admin, максимум 10 вещей, резерв только при оформлении.

**Согласование:** исходное ТЗ допускает 3–5 микросервисов. Запрошенный вариант из шести нужно согласовать с преподавателем.

## Материалы

- [Отчёт по всем пунктам ТЗ](docs/report.md).
- [Диаграмма PNG](docs/diagrams/architecture.png), [SVG](docs/diagrams/architecture.svg), [Mermaid](docs/diagrams/architecture.mmd).
- [Соответствие ТЗ](docs/compliance.md), [план реализации](docs/implementation-plan.md), [исходное задание](docs/assignment.txt).

## Схема микросервисов

![Схема микросервисов ReWear: Catalog, Cart, Order, Notification, Auth и Image](docs/diagrams/architecture.png)

Catalog → RabbitMQ → Cart; Cart/Order → RabbitMQ → Notification → **SignalR только WebSocket**, без SSE/Long Polling. Outbox событийный через PostgreSQL LISTEN/NOTIFY. Redis кеширует общую первую страницу. Фотографии — Image Service + локальный S3/SeaweedFS, выдача по ID через Nginx-кеш; распределённого CDN нет. Пресеты и page_id хранятся в Catalog. OpenTelemetry, Loki/Grafana и LGTM для логов, метрик и трейсов.

## Текущая реализация

[CatalogService](CatalogService) работает на .NET 10, EF Core и PostgreSQL. Публичное API возвращает карточку товара, список с фильтрами и пагинацией, а также страницы каталога с пресетами. Администратор может создавать и редактировать товары. Внутреннее API возвращает товары по списку ID и поддерживает создание, подтверждение и снятие резервов. Изменения доступности по резервам сохраняются вместе с событиями outbox в одной транзакции.

[AuthService](AuthService) и [NotificationService](NotificationService) написаны на Go. У каждого своя PostgreSQL. Notification принимает события Cart и Order через RabbitMQ, сохраняет историю и отправляет уведомления по WebSocket. [Запуск, тесты и примеры запросов](docs/go-services.md).

### Запуск Catalog

Для локального запуска установите .NET 10 SDK и Docker с Compose.

```sh
cd CatalogService
docker compose up -d --wait catalog-db
dotnet run --project CatalogService.API --launch-profile http
```

API применит миграции и добавит недостающие демонстрационные записи при запуске. PostgreSQL доступен на `localhost:5433`, Swagger UI открывается по адресу `http://localhost:5185/swagger`. Параметры подключения из Compose и профиля Development предназначены для локальной разработки.

Повторная генерация диаграммы:

```sh
python3 -m venv .venv
.venv/bin/pip install -r scripts/requirements.txt
.venv/bin/python scripts/render_diagram.py
```
