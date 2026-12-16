-- Preserve the checksums of V1/V2 and every table, key, row and token hash.
ALTER SCHEMA nodyssey RENAME TO noddsay;
COMMENT ON SCHEMA noddsay IS 'noddsay main server application data';
