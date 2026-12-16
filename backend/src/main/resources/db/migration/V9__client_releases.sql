CREATE TABLE noddsay.client_releases (
    platform varchar(10) NOT NULL CHECK(platform IN ('WINDOWS','MACOS')),
    architecture varchar(10) NOT NULL CHECK(architecture IN ('X64','ARM64')),
    version varchar(64) NOT NULL CHECK(version ~ '^(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)$'),
    download_url text NOT NULL CHECK(download_url LIKE 'https://%'),
    sha256 char(64) NOT NULL CHECK(sha256 ~ '^[0-9a-f]{64}$'), size_bytes bigint NOT NULL CHECK(size_bytes>0),
    published_at timestamptz NOT NULL, active boolean NOT NULL DEFAULT false,
    PRIMARY KEY(platform,architecture,version)
);
-- No fabricated public release. Register and activate a verified, hosted build explicitly.
