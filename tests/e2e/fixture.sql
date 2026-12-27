-- Extra synthetic data of the end-to-end tests, added after the demo seed to the disposable database only.
--   * One user per test that signs out: a sign-out ends every session of its user, so these tests cannot share one.
--   * One company without accounts, for the real "empty list" state.
-- The users get the password hash of the seeded user, so no password is needed here.
BEGIN;

CREATE TEMP TABLE e2e_users (login text PRIMARY KEY) ON COMMIT DROP;
INSERT INTO e2e_users
SELECT format('e2e-chromium-%s-%s', locale, width)
FROM unnest(ARRAY['fr', 'en', 'ar']) AS locale, unnest(ARRAY[1440, 768, 390]) AS width;
INSERT INTO e2e_users VALUES
  ('e2e-firefox-fr-1440'), ('e2e-webkit-ar-390'), ('e2e-keyboard-fr-1440'), ('e2e-keyboard-ar-390'), ('e2e-empty');

INSERT INTO core.users (
  id, display_name, is_disabled, created_at, user_name, normalized_user_name, email, normalized_email, email_confirmed,
  password_hash, security_stamp, concurrency_stamp, phone_number_confirmed, two_factor_enabled, lockout_enabled,
  access_failed_count)
SELECT uuidv7(), 'Testeur Démo (synthétique)', false, now(), address, upper(address), address, upper(address), true,
       model.password_hash, gen_random_uuid()::text, gen_random_uuid()::text, false, false, true, 0
FROM e2e_users
CROSS JOIN LATERAL (SELECT login || '@demo.alias.example' AS address) AS a
CROSS JOIN core.users AS model
WHERE model.user_name = 'multi.company@demo.alias.example';

INSERT INTO core.companies (id, name, created_at) VALUES (uuidv7(), 'Mirage Démo SARL', now());

-- Same companies and roles as multi.company: SalesRep in Atlas, SalesManager in Oasis.
INSERT INTO core.memberships (id, company_id, user_id, created_at)
SELECT uuidv7(), m.company_id, u.id, now()
FROM core.users AS u
JOIN e2e_users AS e ON u.user_name = e.login || '@demo.alias.example' AND e.login <> 'e2e-empty'
CROSS JOIN core.memberships AS m
JOIN core.users AS model ON model.id = m.user_id AND model.user_name = 'multi.company@demo.alias.example';

INSERT INTO core.membership_roles (id, company_id, membership_id, role_id)
SELECT uuidv7(), mine.company_id, mine.id, r.role_id
FROM core.memberships AS mine
JOIN core.users AS u ON u.id = mine.user_id
JOIN e2e_users AS e ON u.user_name = e.login || '@demo.alias.example'
JOIN core.memberships AS m ON m.company_id = mine.company_id
JOIN core.users AS model ON model.id = m.user_id AND model.user_name = 'multi.company@demo.alias.example'
JOIN core.membership_roles AS r ON r.membership_id = m.id;

INSERT INTO core.memberships (id, company_id, user_id, created_at)
SELECT uuidv7(), c.id, u.id, now()
FROM core.users AS u, core.companies AS c
WHERE u.user_name = 'e2e-empty@demo.alias.example' AND c.name = 'Mirage Démo SARL';

INSERT INTO core.membership_roles (id, company_id, membership_id, role_id)
SELECT uuidv7(), m.company_id, m.id, r.id
FROM core.memberships AS m
JOIN core.companies AS c ON c.id = m.company_id AND c.name = 'Mirage Démo SARL'
JOIN core.roles AS r ON r.name = 'SalesRep';

COMMIT;
