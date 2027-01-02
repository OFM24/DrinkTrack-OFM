-- La foto de cada consumición. El archivo lo guarda Drop; aquí, solo su identificador. Se puede ejecutar varias veces.
CREATE TABLE IF NOT EXISTS `consumption_photos` (
  `consumption_id` CHAR(36) CHARACTER SET ascii COLLATE ascii_general_ci NOT NULL,
  `photo_id` CHAR(36) CHARACTER SET ascii COLLATE ascii_general_ci NOT NULL,
  PRIMARY KEY (`consumption_id`),
  UNIQUE KEY `ux_consumption_photos` (`photo_id`),
  CONSTRAINT `fk_photos_consumption` FOREIGN KEY (`consumption_id`) REFERENCES `consumptions` (`id`) ON DELETE CASCADE
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;

CREATE TABLE IF NOT EXISTS `discarded_photos` (
  `photo_id` CHAR(36) CHARACTER SET ascii COLLATE ascii_general_ci NOT NULL,
  `due_at` DATETIME(6) NOT NULL COMMENT 'Desde cuándo se puede borrar. Las que se están subiendo también están aquí, con margen',
  PRIMARY KEY (`photo_id`),
  KEY `ix_discarded_due` (`due_at`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='Fotos por borrar del almacén';
