-- Live test-data report: READ-ONLY. It lists what looks like test data before Zuno opens to real
-- users, so the owner can decide what goes. Nothing here changes or deletes anything.
--
-- How to run: open each database in the Neon SQL editor (or psql) and run the matching part.
--   Part 1: the Service database   Part 2: the Rent database   Part 3: the Marketplace database
-- Parts 2 and 3 take the user ids printed by Part 1 (copy them into the IN (...) lists).
--
-- What counts as test data here (known test patterns; review every row before deciding):
--   * accounts whose name starts with "apple", or whose email is a "+" alias of the owner's
--     test mailbox (shajil.0102+...@gmail.com) — the owner's real shajil.0102@gmail.com is NOT matched
--   * accounts on test domains (example.com, zuno.local, test.com)
--   * businesses with nothing live and never booked (likely the bulk-made test businesses)

-- ===== Part 1: Service database ==================================================================

-- 1a. Accounts matching the test patterns.
SELECT u.id, u.first_name, u.last_name, u.email, u.phone_number, r.name AS role, u.created_date
FROM users u
JOIN roles r ON r.id = u.role_id
WHERE u.is_deleted = false
  AND (u.first_name ILIKE 'apple%'
       OR u.email ILIKE 'shajil.0102+%@gmail.com'
       OR u.email ILIKE '%@example.com'
       OR u.email ILIKE '%.zuno.local'
       OR u.email ILIKE '%@zuno.local'
       OR u.email ILIKE '%@test.com')
ORDER BY u.created_date;

-- 1b. How many of each pattern, as a quick summary.
SELECT
  COUNT(*) FILTER (WHERE first_name ILIKE 'apple%')                         AS apple_names,
  COUNT(*) FILTER (WHERE email ILIKE 'shajil.0102+%@gmail.com')             AS owner_aliases,
  COUNT(*) FILTER (WHERE email ILIKE '%@example.com' OR email ILIKE '%zuno.local' OR email ILIKE '%@test.com') AS test_domains,
  COUNT(*)                                                                  AS all_accounts
FROM users
WHERE is_deleted = false;

-- 1c. Businesses with no service and no booking ever: likely made only for testing.
SELECT b.id, b.business_name, u.email, u.phone_number, b.created_date
FROM business_owner_profiles b
JOIN users u ON u.id = b.user_id
WHERE b.is_deleted = false
  AND NOT EXISTS (SELECT 1 FROM business_services s WHERE s.business_owner_profile_id = b.id AND s.is_deleted = false)
  AND NOT EXISTS (SELECT 1 FROM bookings k WHERE k.business_owner_profile_id = b.id)
ORDER BY b.created_date;

-- ===== Part 2: Rent database =====================================================================
-- Replace the ids with the test accounts chosen from Part 1.

SELECT i.id, i.name, i.owner_user_id, i.created_date
FROM rental_items i
WHERE i.owner_user_id IN ('00000000-0000-0000-0000-000000000000')
ORDER BY i.created_date;

SELECT o.id, o.status, o.customer_user_id, o.created_date
FROM rental_orders o
WHERE o.customer_user_id IN ('00000000-0000-0000-0000-000000000000')
ORDER BY o.created_date;

-- ===== Part 3: Marketplace database ==============================================================

-- Posts by the chosen test accounts, plus any post titled like the known test posts ("apples").
SELECT p.id, p.title, p.owner_user_id, p.status, p.created_date
FROM marketplace_posts p
WHERE p.owner_user_id IN ('00000000-0000-0000-0000-000000000000')
   OR p.title ILIKE 'apple%'
ORDER BY p.created_date;
