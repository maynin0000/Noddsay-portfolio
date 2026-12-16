-- Additive transition: retain legacy teams and tokens during client rollout.
ALTER TABLE noddsay.accounts ADD COLUMN display_name varchar(40);
UPDATE noddsay.accounts a SET display_name = t.name FROM noddsay.teams t WHERE t.user_id = a.user_id;
UPDATE noddsay.accounts SET display_name = '플레이어_' || left(user_id::text, 8) WHERE display_name IS NULL;
ALTER TABLE noddsay.accounts ALTER COLUMN display_name SET NOT NULL;
ALTER TABLE noddsay.accounts ADD CONSTRAINT accounts_display_name_length CHECK (char_length(display_name) BETWEEN 2 AND 40);
