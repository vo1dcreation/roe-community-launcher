<?php
declare(strict_types=1);
// Tabellen. Gleicher Aufbau für MySQL (Strato) und SQLite (lokaler Test).

function schema_statements(bool $sqlite): array
{
    $id = $sqlite ? 'INTEGER PRIMARY KEY AUTOINCREMENT' : 'INT UNSIGNED AUTO_INCREMENT PRIMARY KEY';
    $text = $sqlite ? 'TEXT' : 'MEDIUMTEXT';
    $tail = $sqlite ? '' : ' ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_unicode_ci';
    return [
        "CREATE TABLE IF NOT EXISTS {pre}settings (k VARCHAR(64) PRIMARY KEY, v $text NOT NULL)$tail",
        "CREATE TABLE IF NOT EXISTS {pre}tickets (
            id $id,
            public_id VARCHAR(16) NOT NULL UNIQUE,
            code_hash CHAR(64) NOT NULL,
            created DATETIME NOT NULL,
            updated DATETIME NOT NULL,
            status VARCHAR(12) NOT NULL,
            source VARCHAR(12) NOT NULL,
            lang VARCHAR(4) NOT NULL,
            category VARCHAR(16) NOT NULL,
            description $text NOT NULL,
            contact VARCHAR(160) NOT NULL DEFAULT '',
            notify TINYINT NOT NULL DEFAULT 0,
            launcher_version VARCHAR(20) NOT NULL DEFAULT '',
            system_info $text NOT NULL,
            diagnostics $text NOT NULL,
            log $text NOT NULL,
            answer $text NOT NULL,
            answered DATETIME NULL,
            note $text NOT NULL,
            ip_hash CHAR(64) NOT NULL
        )$tail",
        "CREATE TABLE IF NOT EXISTS {pre}ratelimit (k CHAR(64) NOT NULL, created DATETIME NOT NULL)$tail",
        "CREATE TABLE IF NOT EXISTS {pre}samples (
            ts DATETIME NOT NULL,
            region VARCHAR(48) NOT NULL,
            online INT NOT NULL,
            searching INT NOT NULL,
            matches INT NOT NULL
        )$tail",
        "CREATE TABLE IF NOT EXISTS {pre}downloads (day DATE NOT NULL, tag VARCHAR(32) NOT NULL, count INT NOT NULL, PRIMARY KEY (day, tag))$tail",
        $sqlite ? "CREATE INDEX IF NOT EXISTS {pre}i_samples ON {pre}samples (ts)" : "CREATE INDEX {pre}i_samples ON {pre}samples (ts)",
        $sqlite ? "CREATE INDEX IF NOT EXISTS {pre}i_rl ON {pre}ratelimit (k, created)" : "CREATE INDEX {pre}i_rl ON {pre}ratelimit (k, created)",
    ];
}
