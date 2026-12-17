-- Ожидаемые значения сразу после импорта.
SELECT (SELECT count(*) FROM products) AS products_31,
       (SELECT count(*) FROM sizes) AS sizes_35,
       (SELECT count(*) FROM stock_items) AS stock_items_92,
       (SELECT count(*) FROM users) AS users_20,
       (SELECT count(*) FROM orders) AS orders_10,
       (SELECT count(*) FROM order_items) AS order_items_30,
       (SELECT sum(total_available) FROM v_catalog) AS pairs_1274,
       (SELECT sum(total_amount) FROM v_orders) AS rubles_341770;

-- Скидка по апрельским заказам
SELECT discount_percent, count(*) AS models
FROM catalog_on(DATE '2026-05-15')
GROUP BY discount_percent ORDER BY discount_percent;

SELECT * FROM v_catalog ORDER BY product_id LIMIT 3;
