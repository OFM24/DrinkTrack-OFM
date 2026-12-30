-- Esquema de DrinkTrack (MySQL 8.4). Las fechas son UTC; `night` es la jornada, en hora de Madrid y con el corte de madrugada.
-- Se puede ejecutar varias veces: no toca lo que ya existe.

-- Una sola fila. Quien guarda una consumición la bloquea hasta que acaba, y así van de una en una.
CREATE TABLE IF NOT EXISTS `turns` (`id` INT NOT NULL PRIMARY KEY, `last` BIGINT NOT NULL DEFAULT 0) ENGINE=InnoDB;
INSERT IGNORE INTO `turns` (`id`) VALUES (1);

CREATE TABLE IF NOT EXISTS `drinking_groups` (
  `id` CHAR(36) CHARACTER SET ascii COLLATE ascii_general_ci NOT NULL,
  `name` VARCHAR(60) NOT NULL,
  `description` VARCHAR(300) NULL,
  `invite_code` CHAR(8) CHARACTER SET ascii COLLATE ascii_general_ci NOT NULL,
  `created_at` DATETIME(6) NOT NULL,
  PRIMARY KEY (`id`),
  UNIQUE KEY `ux_groups_code` (`invite_code`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;

-- Único enlace con CORE: core_user_id es usuarios.Guid. Está en otra base de datos, quizá en otro servidor, así que no hay clave foránea:
-- quien garantiza que existe es el SSO, al firmar el token. Aquí no se copian ni su email ni sus credenciales; el alias es propio y lo cambia cada uno.
CREATE TABLE IF NOT EXISTS `participants` (
  `id` CHAR(36) CHARACTER SET ascii COLLATE ascii_general_ci NOT NULL,
  `core_user_id` CHAR(36) CHARACTER SET ascii COLLATE ascii_general_ci NOT NULL,
  `alias` VARCHAR(40) NOT NULL,
  `default_group_id` CHAR(36) CHARACTER SET ascii COLLATE ascii_general_ci NULL,
  `units_limit` DECIMAL(4,1) NULL,
  `budget` DECIMAL(8,2) NULL,
  `limit_period` VARCHAR(10) NOT NULL DEFAULT 'Night',
  `daily_streak` INT NOT NULL DEFAULT 0,
  `best_daily_streak` INT NOT NULL DEFAULT 0,
  `weekend_streak` INT NOT NULL DEFAULT 0,
  `best_weekend_streak` INT NOT NULL DEFAULT 0,
  `created_at` DATETIME(6) NOT NULL,
  PRIMARY KEY (`id`),
  UNIQUE KEY `ux_participants_core_user` (`core_user_id`),
  CONSTRAINT `ck_participants_limits` CHECK (`limit_period` IN ('Night', 'Week') AND (`units_limit` IS NULL OR `units_limit` > 0) AND (`budget` IS NULL OR `budget` > 0)),
  CONSTRAINT `fk_participants_group` FOREIGN KEY (`default_group_id`) REFERENCES `drinking_groups` (`id`) ON DELETE SET NULL
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;

CREATE TABLE IF NOT EXISTS `access_sessions` (
  `hash` CHAR(64) CHARACTER SET ascii COLLATE ascii_bin NOT NULL,
  `participant_id` CHAR(36) CHARACTER SET ascii COLLATE ascii_general_ci NOT NULL,
  `is_admin` TINYINT(1) NOT NULL DEFAULT 0,
  `sso_session` VARCHAR(100) CHARACTER SET ascii COLLATE ascii_general_ci NULL,
  `expires_at` DATETIME(6) NOT NULL,
  PRIMARY KEY (`hash`),
  KEY `ix_access_sso_session` (`sso_session`),
  KEY `ix_access_expires` (`expires_at`),
  CONSTRAINT `fk_access_participant` FOREIGN KEY (`participant_id`) REFERENCES `participants` (`id`) ON DELETE CASCADE
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;

CREATE TABLE IF NOT EXISTS `group_members` (
  `id` CHAR(36) CHARACTER SET ascii COLLATE ascii_general_ci NOT NULL,
  `group_id` CHAR(36) CHARACTER SET ascii COLLATE ascii_general_ci NOT NULL,
  `participant_id` CHAR(36) CHARACTER SET ascii COLLATE ascii_general_ci NOT NULL,
  `role` VARCHAR(10) NOT NULL,
  `joined_at` DATETIME(6) NOT NULL,
  PRIMARY KEY (`id`),
  UNIQUE KEY `ux_members` (`group_id`, `participant_id`),
  KEY `ix_members_participant` (`participant_id`),
  CONSTRAINT `ck_members_role` CHECK (`role` IN ('Member', 'Admin')),
  CONSTRAINT `fk_members_group` FOREIGN KEY (`group_id`) REFERENCES `drinking_groups` (`id`) ON DELETE CASCADE,
  CONSTRAINT `fk_members_participant` FOREIGN KEY (`participant_id`) REFERENCES `participants` (`id`) ON DELETE CASCADE
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;

CREATE TABLE IF NOT EXISTS `drinks` (
  `id` CHAR(36) CHARACTER SET ascii COLLATE ascii_general_ci NOT NULL,
  `name` VARCHAR(60) NOT NULL,
  `normalized_name` VARCHAR(80) COLLATE utf8mb4_bin NOT NULL,
  `category` VARCHAR(12) NOT NULL,
  `created_by` CHAR(36) CHARACTER SET ascii COLLATE ascii_general_ci NULL,
  `position` INT NOT NULL DEFAULT 1000,
  `archived_at` DATETIME(6) NULL,
  PRIMARY KEY (`id`),
  UNIQUE KEY `ux_drinks_name` (`normalized_name`),
  CONSTRAINT `ck_drinks_category` CHECK (`category` IN ('Beer', 'Wine', 'Vermouth', 'Cider', 'Mixed', 'Shot', 'Liqueur')),
  CONSTRAINT `fk_drinks_creator` FOREIGN KEY (`created_by`) REFERENCES `participants` (`id`) ON DELETE SET NULL
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;

CREATE TABLE IF NOT EXISTS `drink_formats` (
  `id` CHAR(36) CHARACTER SET ascii COLLATE ascii_general_ci NOT NULL,
  `drink_id` CHAR(36) CHARACTER SET ascii COLLATE ascii_general_ci NOT NULL,
  `name` VARCHAR(40) NOT NULL,
  `volume_ml` INT NOT NULL,
  `alcohol_percentage` DECIMAL(4,1) NOT NULL,
  `points` INT NOT NULL,
  `guide_price` DECIMAL(8,2) NULL,
  `position` INT NOT NULL,
  `archived_at` DATETIME(6) NULL,
  PRIMARY KEY (`id`),
  UNIQUE KEY `ux_formats_name` (`drink_id`, `name`),
  CONSTRAINT `ck_formats` CHECK (`volume_ml` BETWEEN 1 AND 5000 AND `alcohol_percentage` BETWEEN 0 AND 100 AND `points` BETWEEN 1 AND 100 AND (`guide_price` IS NULL OR `guide_price` >= 0)),
  CONSTRAINT `fk_formats_drink` FOREIGN KEY (`drink_id`) REFERENCES `drinks` (`id`) ON DELETE RESTRICT
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;

-- dedupe_key: nombre y localidad sin tildes, mayúsculas ni signos. Lo calcula el dominio, y las casas llevan además a su dueño.
CREATE TABLE IF NOT EXISTS `venues` (
  `id` CHAR(36) CHARACTER SET ascii COLLATE ascii_general_ci NOT NULL,
  `name` VARCHAR(80) NOT NULL,
  `dedupe_key` VARCHAR(220) COLLATE utf8mb4_bin NOT NULL,
  `type` VARCHAR(10) NOT NULL,
  `locality` VARCHAR(60) NULL,
  `latitude` DECIMAL(8,5) NULL,
  `longitude` DECIMAL(8,5) NULL,
  `created_by` CHAR(36) CHARACTER SET ascii COLLATE ascii_general_ci NOT NULL,
  `archived_at` DATETIME(6) NULL,
  PRIMARY KEY (`id`),
  UNIQUE KEY `ux_venues_key` (`dedupe_key`),
  KEY `ix_venues_creator` (`created_by`),
  CONSTRAINT `ck_venues` CHECK (`type` IN ('Bar', 'Pub', 'Pena', 'Home', 'Festival', 'Other') AND (`latitude` IS NULL) = (`longitude` IS NULL) AND (`type` <> 'Home' OR `latitude` IS NULL)),
  CONSTRAINT `fk_venues_creator` FOREIGN KEY (`created_by`) REFERENCES `participants` (`id`) ON DELETE RESTRICT
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;

-- current_venue: un solo alcalde vigente por local.
CREATE TABLE IF NOT EXISTS `venue_mayors` (
  `id` CHAR(36) CHARACTER SET ascii COLLATE ascii_general_ci NOT NULL,
  `venue_id` CHAR(36) CHARACTER SET ascii COLLATE ascii_general_ci NOT NULL,
  `participant_id` CHAR(36) CHARACTER SET ascii COLLATE ascii_general_ci NOT NULL,
  `points` INT NOT NULL,
  `since` DATETIME(6) NOT NULL,
  `until` DATETIME(6) NULL,
  `current_venue` CHAR(36) CHARACTER SET ascii COLLATE ascii_general_ci GENERATED ALWAYS AS (IF(`until` IS NULL, `venue_id`, NULL)) VIRTUAL,
  PRIMARY KEY (`id`),
  UNIQUE KEY `ux_mayors_current` (`current_venue`),
  KEY `ix_mayors_venue` (`venue_id`, `since`),
  KEY `ix_mayors_participant` (`participant_id`),
  CONSTRAINT `fk_mayors_venue` FOREIGN KEY (`venue_id`) REFERENCES `venues` (`id`) ON DELETE RESTRICT,
  CONSTRAINT `fk_mayors_participant` FOREIGN KEY (`participant_id`) REFERENCES `participants` (`id`) ON DELETE CASCADE
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;

CREATE TABLE IF NOT EXISTS `drinking_events` (
  `id` CHAR(36) CHARACTER SET ascii COLLATE ascii_general_ci NOT NULL,
  `name` VARCHAR(80) NOT NULL,
  `group_id` CHAR(36) CHARACTER SET ascii COLLATE ascii_general_ci NULL,
  `created_by` CHAR(36) CHARACTER SET ascii COLLATE ascii_general_ci NOT NULL,
  `starts_at` DATETIME(6) NOT NULL,
  `ends_at` DATETIME(6) NOT NULL,
  `closed_at` DATETIME(6) NULL,
  `summary` JSON NULL,
  PRIMARY KEY (`id`),
  KEY `ix_events_group` (`group_id`, `starts_at`),
  KEY `ix_events_open` (`closed_at`, `ends_at`),
  KEY `ix_events_creator` (`created_by`),
  CONSTRAINT `ck_events` CHECK (`ends_at` > `starts_at` AND (`closed_at` IS NULL) = (`summary` IS NULL)),
  CONSTRAINT `fk_events_group` FOREIGN KEY (`group_id`) REFERENCES `drinking_groups` (`id`) ON DELETE CASCADE,
  CONSTRAINT `fk_events_creator` FOREIGN KEY (`created_by`) REFERENCES `participants` (`id`) ON DELETE CASCADE
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;

CREATE TABLE IF NOT EXISTS `event_participants` (
  `id` CHAR(36) CHARACTER SET ascii COLLATE ascii_general_ci NOT NULL,
  `event_id` CHAR(36) CHARACTER SET ascii COLLATE ascii_general_ci NOT NULL,
  `participant_id` CHAR(36) CHARACTER SET ascii COLLATE ascii_general_ci NOT NULL,
  `joined_at` DATETIME(6) NOT NULL,
  PRIMARY KEY (`id`),
  UNIQUE KEY `ux_event_participants` (`event_id`, `participant_id`),
  KEY `ix_event_participants_participant` (`participant_id`),
  CONSTRAINT `fk_event_participants_event` FOREIGN KEY (`event_id`) REFERENCES `drinking_events` (`id`) ON DELETE CASCADE,
  CONSTRAINT `fk_event_participants_participant` FOREIGN KEY (`participant_id`) REFERENCES `participants` (`id`) ON DELETE CASCADE
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;

CREATE TABLE IF NOT EXISTS `rounds` (
  `id` CHAR(36) CHARACTER SET ascii COLLATE ascii_general_ci NOT NULL,
  `invited_by` CHAR(36) CHARACTER SET ascii COLLATE ascii_general_ci NOT NULL,
  `format_id` CHAR(36) CHARACTER SET ascii COLLATE ascii_general_ci NOT NULL,
  `group_id` CHAR(36) CHARACTER SET ascii COLLATE ascii_general_ci NULL,
  `venue_id` CHAR(36) CHARACTER SET ascii COLLATE ascii_general_ci NULL,
  `event_id` CHAR(36) CHARACTER SET ascii COLLATE ascii_general_ci NULL,
  `total_cost` DECIMAL(8,2) NULL,
  `night` DATE NOT NULL,
  `recorded_at` DATETIME(6) NOT NULL,
  PRIMARY KEY (`id`),
  KEY `ix_rounds_inviter` (`invited_by`, `format_id`, `recorded_at`),
  KEY `ix_rounds_group` (`group_id`),
  KEY `ix_rounds_event` (`event_id`),
  CONSTRAINT `ck_rounds_cost` CHECK (`total_cost` IS NULL OR `total_cost` >= 0),
  CONSTRAINT `fk_rounds_inviter` FOREIGN KEY (`invited_by`) REFERENCES `participants` (`id`) ON DELETE CASCADE,
  CONSTRAINT `fk_rounds_format` FOREIGN KEY (`format_id`) REFERENCES `drink_formats` (`id`) ON DELETE RESTRICT,
  CONSTRAINT `fk_rounds_group` FOREIGN KEY (`group_id`) REFERENCES `drinking_groups` (`id`) ON DELETE SET NULL,
  CONSTRAINT `fk_rounds_venue` FOREIGN KEY (`venue_id`) REFERENCES `venues` (`id`) ON DELETE RESTRICT,
  CONSTRAINT `fk_rounds_event` FOREIGN KEY (`event_id`) REFERENCES `drinking_events` (`id`) ON DELETE SET NULL
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;

-- Copia de cómo era la bebida al apuntarla: el catálogo puede cambiar después. points, alcohol_grams y standard_units son totales, con la cantidad incluida.
CREATE TABLE IF NOT EXISTS `consumptions` (
  `id` CHAR(36) CHARACTER SET ascii COLLATE ascii_general_ci NOT NULL,
  `participant_id` CHAR(36) CHARACTER SET ascii COLLATE ascii_general_ci NOT NULL,
  `drink_id` CHAR(36) CHARACTER SET ascii COLLATE ascii_general_ci NOT NULL,
  `format_id` CHAR(36) CHARACTER SET ascii COLLATE ascii_general_ci NOT NULL,
  `drink_name` VARCHAR(60) NOT NULL,
  `format_name` VARCHAR(40) NOT NULL,
  `category` VARCHAR(12) NOT NULL,
  `unit_points` INT NOT NULL,
  `volume_ml` INT NOT NULL,
  `alcohol_percentage` DECIMAL(4,1) NOT NULL,
  `quantity` INT NOT NULL,
  `points` INT NOT NULL,
  `alcohol_grams` DECIMAL(9,2) NOT NULL,
  `standard_units` DECIMAL(8,2) NOT NULL,
  `unit_price` DECIMAL(8,2) NULL,
  `consumed_at` DATETIME(6) NOT NULL,
  `recorded_at` DATETIME(6) NOT NULL,
  `night` DATE NOT NULL,
  `venue_id` CHAR(36) CHARACTER SET ascii COLLATE ascii_general_ci NULL,
  `event_id` CHAR(36) CHARACTER SET ascii COLLATE ascii_general_ci NULL,
  `round_id` CHAR(36) CHARACTER SET ascii COLLATE ascii_general_ci NULL,
  PRIMARY KEY (`id`),
  -- Ranking por fechas, sin leer la tabla entera; el de un grupo entra por participante.
  KEY `ix_consumptions_night` (`night`, `participant_id`, `points`, `quantity`),
  KEY `ix_consumptions_participant` (`participant_id`, `night`),
  KEY `ix_consumptions_venue` (`venue_id`, `night`),
  KEY `ix_consumptions_event` (`event_id`, `participant_id`),
  KEY `ix_consumptions_feed` (`consumed_at`, `id`),
  KEY `ix_consumptions_double_tap` (`participant_id`, `format_id`, `recorded_at`),
  CONSTRAINT `ck_consumptions` CHECK (`quantity` BETWEEN 1 AND 10 AND `points` = `unit_points` * `quantity` AND `unit_points` > 0 AND `volume_ml` > 0 AND (`unit_price` IS NULL OR `unit_price` >= 0) AND `category` IN ('Beer', 'Wine', 'Vermouth', 'Cider', 'Mixed', 'Shot', 'Liqueur')),
  CONSTRAINT `fk_consumptions_participant` FOREIGN KEY (`participant_id`) REFERENCES `participants` (`id`) ON DELETE CASCADE,
  CONSTRAINT `fk_consumptions_drink` FOREIGN KEY (`drink_id`) REFERENCES `drinks` (`id`) ON DELETE RESTRICT,
  CONSTRAINT `fk_consumptions_format` FOREIGN KEY (`format_id`) REFERENCES `drink_formats` (`id`) ON DELETE RESTRICT,
  CONSTRAINT `fk_consumptions_venue` FOREIGN KEY (`venue_id`) REFERENCES `venues` (`id`) ON DELETE RESTRICT,
  CONSTRAINT `fk_consumptions_event` FOREIGN KEY (`event_id`) REFERENCES `drinking_events` (`id`) ON DELETE SET NULL,
  CONSTRAINT `fk_consumptions_round` FOREIGN KEY (`round_id`) REFERENCES `rounds` (`id`) ON DELETE SET NULL
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;

CREATE TABLE IF NOT EXISTS `round_recipients` (
  `id` CHAR(36) CHARACTER SET ascii COLLATE ascii_general_ci NOT NULL,
  `round_id` CHAR(36) CHARACTER SET ascii COLLATE ascii_general_ci NOT NULL,
  `participant_id` CHAR(36) CHARACTER SET ascii COLLATE ascii_general_ci NOT NULL,
  `consumption_id` CHAR(36) CHARACTER SET ascii COLLATE ascii_general_ci NOT NULL,
  PRIMARY KEY (`id`),
  UNIQUE KEY `ux_recipients` (`round_id`, `participant_id`),
  UNIQUE KEY `ux_recipients_consumption` (`consumption_id`),
  KEY `ix_recipients_participant` (`participant_id`),
  CONSTRAINT `fk_recipients_round` FOREIGN KEY (`round_id`) REFERENCES `rounds` (`id`) ON DELETE CASCADE,
  CONSTRAINT `fk_recipients_participant` FOREIGN KEY (`participant_id`) REFERENCES `participants` (`id`) ON DELETE CASCADE,
  CONSTRAINT `fk_recipients_consumption` FOREIGN KEY (`consumption_id`) REFERENCES `consumptions` (`id`) ON DELETE CASCADE
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;

CREATE TABLE IF NOT EXISTS `reactions` (
  `id` CHAR(36) CHARACTER SET ascii COLLATE ascii_general_ci NOT NULL,
  `consumption_id` CHAR(36) CHARACTER SET ascii COLLATE ascii_general_ci NOT NULL,
  `participant_id` CHAR(36) CHARACTER SET ascii COLLATE ascii_general_ci NOT NULL,
  `type` VARCHAR(10) NOT NULL,
  PRIMARY KEY (`id`),
  UNIQUE KEY `ux_reactions` (`consumption_id`, `participant_id`),
  KEY `ix_reactions_participant` (`participant_id`),
  CONSTRAINT `ck_reactions_type` CHECK (`type` IN ('Cheers', 'Fire', 'Skull', 'Clap')),
  CONSTRAINT `fk_reactions_consumption` FOREIGN KEY (`consumption_id`) REFERENCES `consumptions` (`id`) ON DELETE CASCADE,
  CONSTRAINT `fk_reactions_participant` FOREIGN KEY (`participant_id`) REFERENCES `participants` (`id`) ON DELETE CASCADE
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;

CREATE TABLE IF NOT EXISTS `achievements` (
  `code` VARCHAR(30) CHARACTER SET ascii COLLATE ascii_bin NOT NULL,
  `name` VARCHAR(60) NOT NULL,
  `description` VARCHAR(200) NOT NULL,
  `repeatable` TINYINT(1) NOT NULL DEFAULT 0,
  `position` INT NOT NULL,
  PRIMARY KEY (`code`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;

-- context: vacío en los que se consiguen una vez; en los repetibles, de qué. La clave única impide darlo dos veces.
CREATE TABLE IF NOT EXISTS `participant_achievements` (
  `id` CHAR(36) CHARACTER SET ascii COLLATE ascii_general_ci NOT NULL,
  `participant_id` CHAR(36) CHARACTER SET ascii COLLATE ascii_general_ci NOT NULL,
  `code` VARCHAR(30) CHARACTER SET ascii COLLATE ascii_bin NOT NULL,
  `context` VARCHAR(40) CHARACTER SET ascii COLLATE ascii_general_ci NOT NULL DEFAULT '',
  `consumption_id` CHAR(36) CHARACTER SET ascii COLLATE ascii_general_ci NULL,
  `event_id` CHAR(36) CHARACTER SET ascii COLLATE ascii_general_ci NULL,
  `unlocked_at` DATETIME(6) NOT NULL,
  PRIMARY KEY (`id`),
  UNIQUE KEY `ux_unlocked` (`participant_id`, `code`, `context`),
  CONSTRAINT `fk_unlocked_participant` FOREIGN KEY (`participant_id`) REFERENCES `participants` (`id`) ON DELETE CASCADE,
  CONSTRAINT `fk_unlocked_achievement` FOREIGN KEY (`code`) REFERENCES `achievements` (`code`) ON DELETE RESTRICT,
  CONSTRAINT `fk_unlocked_consumption` FOREIGN KEY (`consumption_id`) REFERENCES `consumptions` (`id`) ON DELETE SET NULL,
  CONSTRAINT `fk_unlocked_event` FOREIGN KEY (`event_id`) REFERENCES `drinking_events` (`id`) ON DELETE SET NULL
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;

CREATE TABLE IF NOT EXISTS `notices` (
  `id` CHAR(36) CHARACTER SET ascii COLLATE ascii_general_ci NOT NULL,
  `kind` VARCHAR(12) NOT NULL,
  `participant_id` CHAR(36) CHARACTER SET ascii COLLATE ascii_general_ci NULL,
  `previous_id` CHAR(36) CHARACTER SET ascii COLLATE ascii_general_ci NULL,
  `venue_id` CHAR(36) CHARACTER SET ascii COLLATE ascii_general_ci NULL,
  `group_id` CHAR(36) CHARACTER SET ascii COLLATE ascii_general_ci NULL,
  `event_id` CHAR(36) CHARACTER SET ascii COLLATE ascii_general_ci NULL,
  `achievement_code` VARCHAR(30) CHARACTER SET ascii COLLATE ascii_bin NULL,
  `count` INT NULL,
  `at` DATETIME(6) NOT NULL,
  PRIMARY KEY (`id`),
  KEY `ix_notices_at` (`at`, `id`),
  CONSTRAINT `fk_notices_participant` FOREIGN KEY (`participant_id`) REFERENCES `participants` (`id`) ON DELETE CASCADE,
  CONSTRAINT `fk_notices_previous` FOREIGN KEY (`previous_id`) REFERENCES `participants` (`id`) ON DELETE SET NULL,
  CONSTRAINT `fk_notices_venue` FOREIGN KEY (`venue_id`) REFERENCES `venues` (`id`) ON DELETE CASCADE,
  CONSTRAINT `fk_notices_group` FOREIGN KEY (`group_id`) REFERENCES `drinking_groups` (`id`) ON DELETE CASCADE,
  CONSTRAINT `fk_notices_event` FOREIGN KEY (`event_id`) REFERENCES `drinking_events` (`id`) ON DELETE CASCADE
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;

-- MySQL no considera iguales dos nulos, de ahí group_key: un líder por mes y ámbito, también en el de todos.
CREATE TABLE IF NOT EXISTS `ranking_leaders` (
  `id` CHAR(36) CHARACTER SET ascii COLLATE ascii_general_ci NOT NULL,
  `group_id` CHAR(36) CHARACTER SET ascii COLLATE ascii_general_ci NULL,
  `group_key` CHAR(36) CHARACTER SET ascii COLLATE ascii_general_ci GENERATED ALWAYS AS (IFNULL(`group_id`, 'global')) VIRTUAL,
  `month` DATE NOT NULL,
  `participant_id` CHAR(36) CHARACTER SET ascii COLLATE ascii_general_ci NOT NULL,
  PRIMARY KEY (`id`),
  UNIQUE KEY `ux_leaders` (`group_key`, `month`),
  KEY `ix_leaders_group` (`group_id`),
  CONSTRAINT `fk_leaders_group` FOREIGN KEY (`group_id`) REFERENCES `drinking_groups` (`id`) ON DELETE CASCADE,
  CONSTRAINT `fk_leaders_participant` FOREIGN KEY (`participant_id`) REFERENCES `participants` (`id`) ON DELETE CASCADE
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;
