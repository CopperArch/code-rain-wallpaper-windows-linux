WITH RECURSIVE tree AS (
  SELECT id, parent_id, name, 1 AS depth
  FROM nodes WHERE parent_id IS NULL
  UNION ALL
  SELECT n.id, n.parent_id, n.name, t.depth + 1
  FROM nodes n JOIN tree t ON n.parent_id = t.id
)
SELECT name, depth FROM tree ORDER BY depth, name;

SELECT c.name, COUNT(o.id) AS orders, SUM(o.total) AS revenue,
  RANK() OVER (ORDER BY SUM(o.total) DESC) AS position
FROM customers c LEFT JOIN orders o ON o.customer_id = c.id
WHERE o.created_at >= CURRENT_DATE - INTERVAL '90 days'
GROUP BY c.name HAVING SUM(o.total) > 1000
ORDER BY revenue DESC LIMIT 25;

CREATE INDEX idx_orders_customer ON orders (customer_id, created_at);

UPDATE accounts SET balance = balance - 250 WHERE id = 7 AND balance >= 250;
INSERT INTO audit_log (account_id, action, amount) VALUES (7, 'debit', 250);
