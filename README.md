# Чудо Обувь

Учебное приложение для заказа обуви в торговом зале. Интерфейс написан на C# и WPF, данные хранятся в PostgreSQL. Приложение обращается к базе через Npgsql.

## Запуск готового приложения

Понадобятся Windows x64, .NET Desktop Runtime 10 и доступ к PostgreSQL. Проект проверен на PostgreSQL 18. Для запуска готовой сборки Visual Studio не требуется.

1. Скопируйте репозиторий на компьютер. Оставьте [папку Release](Release) целиком вместе с библиотеками и изображениями.
2. При первой установке создайте базу и загрузите данные по [инструкции](Database/README.md). В `03_data.sql` проверьте путь к папке `Database/Import` с пятью CSV. Для уже заполненной базы пропустите этот шаг.
3. В папке `Release` скопируйте `appsettings.example.json` под именем `appsettings.json`. Если уже запускали приложение, файл мог создаться автоматически.
4. В `appsettings.json` замените `ТВОЙ_ПАРОЛЬ` на пароль PostgreSQL. По умолчанию используются `localhost:5432`, база `chudo_obuv` и роль `postgres`.
5. Запустите `Release\ChudoObuv.exe`. В исходном каталоге 31 модель обуви.

## Запуск из исходников

Установите .NET 10 SDK с поддержкой WPF. В папке `ChudoObuv` создайте свой `appsettings.json` по [шаблону](ChudoObuv/appsettings.example.json) и укажите параметры подключения. Из корня репозитория выполните в PowerShell

```powershell
dotnet run --project ChudoObuv
```

Для повторной сборки комплекта выполните

```powershell
dotnet publish ChudoObuv/ChudoObuv.csproj -c Release -p:DebugType=None -p:DebugSymbols=false -o Release
```

Личный `appsettings.json` исключён из Git и публикации. При передаче папки вручную убедитесь, что в ней остался только шаблон настроек.

## Возможности

Гостю доступен каталог. Для входа введите логин и нажмите Enter. В учебной версии пароль пользователя не требуется.

| Логин | Роль | Возможности |
|---|---|---|
| `asidorova` | Клиент | Поиск по названию и описанию, фильтр по категории, сортировка по цене, выбор размера, корзина и оформление заказа |
| `papetrov` | Менеджер | Все возможности клиента, выбор покупателя, просмотр состава и удаление заказов |
| `isivanov` | Администратор | Все возможности менеджера, изменение даты и удаление отдельных позиций |

Цена учитывает скидку 25% на модели без заказов в предыдущем календарном месяце. Наличие рассчитывается по всем размерам модели. При остатке до трёх пар включительно карточка выделяется красным.

Заказ и списание остатков сохраняются в одной транзакции. При удалении заказа или отдельной позиции пары возвращаются на склад.

## ER-диаграмма базы данных

В `products` хранится модель обуви, а в `stock_items` — остаток для конкретного размера. Каждая строка `order_items` связывает заказ с такой парой «модель и размер» и сохраняет цену на момент покупки.

```mermaid
erDiagram
    categories ||..o{ subcategories : "включает"
    subcategories ||..o{ products : "объединяет"
    manufacturers ||..o{ products : "выпускает"
    products ||..o{ stock_items : "имеет варианты"
    sizes ||..o{ stock_items : "задаёт размер"
    roles ||..o{ users : "назначена"
    users ||..o{ orders : "покупатель"
    orders ||--o{ order_items : "содержит"
    stock_items ||--o{ order_items : "входит в заказ"

    categories {
        integer id PK
        text name UK
    }
    subcategories {
        integer id PK
        integer category_id FK
        text name
    }
    manufacturers {
        integer id PK
        text name UK
    }
    products {
        integer id PK
        integer subcategory_id FK
        integer manufacturer_id FK
        text name
        text image_file
        text description
        text composition
        numeric price "12,2"
    }
    sizes {
        integer id PK
        numeric size_value UK "4,1"
    }
    stock_items {
        integer id PK
        integer product_id FK
        integer size_id FK
        integer available
    }
    roles {
        integer id PK
        text name UK
    }
    users {
        integer id PK
        integer role_id FK
        text login UK
        text last_name
        text first_name
        text patronymic
    }
    orders {
        integer id PK
        integer customer_id FK
        date order_date
    }
    order_items {
        integer order_id PK, FK
        integer stock_item_id PK, FK
        integer quantity
        numeric unit_price "12,2"
    }
```

**PK** — первичный ключ, **FK** — внешний ключ, **UK** — уникальное поле. В `order_items` два внешних ключа вместе образуют первичный ключ.

<details>
<summary>Уникальные сочетания полей</summary>

| Таблица | Какие поля вместе должны быть уникальны |
|---|---|
| `subcategories` | `category_id`, `name` |
| `products` | `manufacturer_id`, `name` |
| `stock_items` | `product_id`, `size_id` |

</details>

## Материалы

- [ER-диаграмма для печати (PDF)](Database/ER-diagram.pdf)
- [SQL-схема, ограничения и представления](Database/02_schema.sql)
- [Импорт через COPY](Database/03_data.sql) и [исходные CSV](Database/Import/)
- [Проверка первоначального импорта](Database/04_check.sql)
