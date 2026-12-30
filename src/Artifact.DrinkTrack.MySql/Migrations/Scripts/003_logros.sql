-- Catálogo de logros. Las reglas están en AchievementEvaluationService; aquí, solo cómo se llaman. Se puede repetir.
INSERT INTO `achievements` (`code`, `name`, `description`, `repeatable`, `position`) VALUES
  ('estreno', 'Estreno', 'Apunta tu primera bebida.', 0, 1),
  ('ruteros', 'Ruteros', 'Pasa por 3 locales distintos en una noche.', 0, 2),
  ('ultimo-en-pie', 'El último en pie', 'Apunta algo pasadas las 4 de la madrugada.', 0, 3),
  ('sommelier', 'Sommelier', 'Prueba 4 tipos de bebida distintos en una jornada.', 0, 4),
  ('fiel-al-local', 'Fiel al local', 'Ve 10 noches al mismo sitio.', 0, 5),
  ('generoso', 'Generoso', 'Invita a 5 rondas.', 0, 6),
  ('mvp-evento', 'MVP', 'Acaba un evento en primera posición.', 1, 7),
  ('racha-de-hierro', 'Racha de hierro', 'Sal 4 fines de semana seguidos.', 0, 8),
  ('alcalde', 'Alcalde', 'Sé quien más puntos tiene en un local.', 0, 9),
  ('explorador', 'Explorador', 'Conoce 10 locales distintos.', 0, 10),
  ('catador', 'Catador', 'Prueba 10 bebidas distintas.', 0, 11),
  ('centurion', 'Centurión', 'Llega a 100 puntos.', 0, 12) AS `nuevo`
ON DUPLICATE KEY UPDATE `name` = `nuevo`.`name`, `description` = `nuevo`.`description`, `repeatable` = `nuevo`.`repeatable`, `position` = `nuevo`.`position`;
