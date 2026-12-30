-- Para un MySQL 8.4 compartido: la base de datos de DrinkTrack y un usuario que solo ve la suya. Las tablas y el catálogo los crea la aplicación al arrancar.
-- Se ejecuta como root y se puede repetir. Cambia antes la contraseña (solo letras y números, por ejemplo: openssl rand -hex 24):
--   sed 's/CAMBIAME/<contraseña>/' mysql/crear.sql | docker exec -i <contenedor> sh -c 'mysql -uroot -p"$MYSQL_ROOT_PASSWORD"'
CREATE DATABASE IF NOT EXISTS `drinktrack` CHARACTER SET utf8mb4 COLLATE utf8mb4_0900_ai_ci;
CREATE USER IF NOT EXISTS 'drinktrack'@'%' IDENTIFIED BY 'CAMBIAME';
GRANT SELECT, INSERT, UPDATE, DELETE, CREATE, ALTER, DROP, INDEX, REFERENCES ON `drinktrack`.* TO 'drinktrack'@'%';
