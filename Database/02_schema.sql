-- Все дальнейшие файлы запускать в chudo_obuv.
BEGIN;
DO $$
BEGIN
    IF current_database() <> 'chudo_obuv' THEN
        RAISE EXCEPTION 'Подключитесь к базе chudo_obuv';
    END IF;
END $$;
SET LOCAL search_path = public;

CREATE TABLE roles (
    id integer GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    name text NOT NULL UNIQUE
);

CREATE TABLE users (
    id integer GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    role_id integer NOT NULL REFERENCES roles(id),
    login text NOT NULL UNIQUE CHECK (btrim(login) <> ''),
    last_name text NOT NULL,
    first_name text NOT NULL,
    patronymic text
);

CREATE TABLE categories (
    id integer GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    name text NOT NULL UNIQUE
);

CREATE TABLE subcategories (
    id integer GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    category_id integer NOT NULL REFERENCES categories(id),
    name text NOT NULL,
    UNIQUE (category_id, name)
);

CREATE TABLE manufacturers (
    id integer GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    name text NOT NULL UNIQUE
);

CREATE TABLE products (
    id integer GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    subcategory_id integer NOT NULL REFERENCES subcategories(id),
    manufacturer_id integer NOT NULL REFERENCES manufacturers(id),
    name text NOT NULL,
    image_file text,
    description text NOT NULL,
    composition text NOT NULL,
    price numeric(12,2) NOT NULL CHECK (price > 0),
    UNIQUE (manufacturer_id, name)
);

CREATE TABLE sizes (
    id integer GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    size_value numeric(4,1) NOT NULL UNIQUE CHECK (size_value > 0)
);

-- Модель и размер
CREATE TABLE stock_items (
    id integer GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    product_id integer NOT NULL REFERENCES products(id),
    size_id integer NOT NULL REFERENCES sizes(id),
    available integer NOT NULL DEFAULT 0 CHECK (available >= 0),
    UNIQUE (product_id, size_id)
);

CREATE TABLE orders (
    id integer GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    customer_id integer NOT NULL REFERENCES users(id),
    order_date date NOT NULL DEFAULT CURRENT_DATE
);

-- Цена на момент покупки
CREATE TABLE order_items (
    order_id integer NOT NULL REFERENCES orders(id) ON DELETE CASCADE,
    stock_item_id integer NOT NULL REFERENCES stock_items(id),
    quantity integer NOT NULL CHECK (quantity > 0),
    unit_price numeric(12,2) NOT NULL CHECK (unit_price >= 0),
    PRIMARY KEY (order_id, stock_item_id)
);

CREATE INDEX orders_date_idx ON orders(order_date);
CREATE INDEX order_items_stock_idx ON order_items(stock_item_id);

-- Каталог на выбранную дату
CREATE FUNCTION catalog_on(as_of_date date)
RETURNS TABLE (
    product_id integer, category text, subcategory text, name text,
    manufacturer text, image_file text, description text, composition text,
    price numeric, discount_percent integer, final_price numeric,
    total_available bigint, availability text, low_stock boolean
) LANGUAGE sql STABLE SET search_path = public AS $$
    WITH bounds AS (
        SELECT date_trunc('month', as_of_date::timestamp)::date AS month_start
    ),
    -- Модели за прошлый месяц
    ordered AS (
        SELECT DISTINCT s.product_id
        FROM orders o
        JOIN order_items i ON i.order_id = o.id
        JOIN stock_items s ON s.id = i.stock_item_id
        CROSS JOIN bounds b
        WHERE o.order_date >= b.month_start - interval '1 month'
          AND o.order_date < b.month_start
    ),
    -- Остаток по всем размерам
    stock AS (
        SELECT product_id, sum(available) AS qty
        FROM stock_items GROUP BY product_id
    )
    SELECT p.id, c.name, sc.name, p.name, m.name, p.image_file,
           p.description, p.composition, p.price,
           -- Нет заказов: скидка 25%
           CASE WHEN o.product_id IS NULL THEN 25 ELSE 0 END,
           CASE WHEN o.product_id IS NULL THEN round(p.price * 0.75, 2) ELSE p.price END,
           coalesce(s.qty, 0),
           CASE WHEN s.qty > 5 THEN 'Много' ELSE 'Мало' END,
           coalesce(s.qty, 0) <= 3
    FROM products p
    JOIN subcategories sc ON sc.id = p.subcategory_id
    JOIN categories c ON c.id = sc.category_id
    JOIN manufacturers m ON m.id = p.manufacturer_id
    LEFT JOIN stock s ON s.product_id = p.id
    LEFT JOIN ordered o ON o.product_id = p.id;
$$;

CREATE VIEW v_catalog AS SELECT * FROM catalog_on(CURRENT_DATE);

-- Итоги заказов
CREATE VIEW v_orders AS
SELECT o.id AS order_id, o.order_date, o.customer_id,
       concat_ws(' ', u.last_name, u.first_name, u.patronymic) AS customer_name,
       coalesce(sum(i.quantity * i.unit_price), 0) AS total_amount
FROM orders o
JOIN users u ON u.id = o.customer_id
LEFT JOIN order_items i ON i.order_id = o.id
GROUP BY o.id, u.id;
COMMIT;
