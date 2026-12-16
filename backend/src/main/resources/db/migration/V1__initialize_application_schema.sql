-- Application tables belong to nodyssey; Flyway history remains in public.
-- Domain tables are introduced by the corresponding API implementation Stories.
CREATE SCHEMA nodyssey;
COMMENT ON SCHEMA nodyssey IS 'NODYSSEY main server application data';
