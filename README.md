# DrinkTrack-OFM

Registro social de lo que bebéis: puntos, rondas, eventos y rankings entre amigos. API en .NET 10, MySQL 8.4 y panel en React, pensado para el móvil. Se entra con [SSO-OFM](https://github.com/OFM24/SSO-OFM).

- **Apuntar en un toque:** repetir la última, tus cuatro habituales o «¡Yo también!» en lo que ha tomado un amigo. El local y el evento vienen puestos, y todo se puede deshacer.
- **Rondas:** una para toda la mesa de una vez, y la cuenta de a quién le toca pagar.
- **Grupos y eventos:** cada grupo tiene su ranking y su actividad. Un evento recoge solo lo que se apunta mientras dura, y al cerrarse da su resumen.
- **Competición:** rankings por periodo, grupo, evento y tipo de bebida, alcalde de cada local, rachas, 12 logros, cara a cara y resumen del mes y del año.
- **Fotos:** a cada bebida se le puede poner la suya. Las guarda [Drop-OFM](https://github.com/OFM24/Drop-OFM), pero nadie necesita acceso a Drop para subirlas ni para verlas.
- **Consumo consciente:** cada bebida lleva sus UBE, y quien quiera se pone un aviso que solo ve él y que nunca le impide apuntar.

El modelo de dominio, el esquema y las capas están en [docs/diseno.md](docs/diseno.md).

## Puesta en marcha

1. Registra la aplicación en el SSO (siguiente apartado).
2. Copia `.env.example` a `.env`, rellénalo y ejecuta `docker compose up -d --build`.
3. Pon delante un proxy con HTTPS e indica su red en `DRINKTRACK_PROXY`.

La base de datos se crea y se actualiza sola al arrancar. `/health` comprueba también MySQL; `/health/live`, solo el proceso.

Para desarrollar sin Docker, con `ASPNETCORE_ENVIRONMENT=Development` se admite `http`:

```powershell
$env:ConnectionStrings__DrinkTrack = "Server=127.0.0.1;Port=3311;Database=drinktrack;User ID=drinktrack;Password=<contraseña>"
$env:DrinkTrack__MasterKey = "<openssl rand -base64 32>"
$env:DrinkTrack__Sso__Authority = "https://localhost:7443/"
$env:DrinkTrack__Sso__ClientId = "drinktrack"
$env:DrinkTrack__Sso__ClientSecret = "<secreto>"
dotnet run --project src/DrinkTrack.Api   # http://localhost:5290
```

## Registro en el SSO

En la configuración de SSO-OFM (cambia el dominio). El secreto va fuera del repositorio:

```json
"Clientes": [
  {
    "ClientId": "drinktrack", "Nombre": "DrinkTrack",
    "RedirectUris": [ "https://drinktrack.example.com/api/sso/vuelta" ],
    "LogoutUri": "https://drinktrack.example.com/api/sso/cierre",
    "InicioUri": "https://drinktrack.example.com/api/sso/entrar",
    "ExigeRol": true, "Roles": [ "miembro", "admin" ]
  }
]
```

Para las fotos, añade `"Audiencias": [ "drop" ]` a este cliente: es el permiso para llamar a Drop (ver [Fotos](#fotos)).

Para dar acceso a alguien: asigna DrinkTrack a su empresa y, en la ficha del usuario, uno de los dos roles. Al entrar en el SSO verá DrinkTrack en «Mis aplicaciones».

| Rol | Puede |
| --- | --- |
| `miembro` | Todo lo suyo, crear grupos, eventos y locales, y añadir bebidas al catálogo. Sus puntos se calculan solos |
| `admin` | Además, ajustar puntos y archivar bebidas y locales |

- La sesión dura 2 horas (`DrinkTrack:SessionMinutes`) y se renueva pasando por el SSO. Ese es el tiempo máximo que sigue dentro quien pierde el rol. Cerrar la sesión en el SSO la cierra también aquí.
- Aquí se guarda el GUID del usuario en `CORE`, nunca su email ni sus credenciales. Su nombre solo se usa la primera vez, como alias inicial, y cada uno lo cambia en su perfil.

## Desplegar con ZeroDeployer

[ZeroDeployer-OFM](https://github.com/OFM24/ZeroDeployer-OFM) la construye y la levanta sin cortes, y lee su configuración de [AppConfig-OFM](https://github.com/OFM24/AppConfig-OFM) en cada despliegue.

1. Crea la base de datos y su usuario en el MySQL 8.4 del entorno con [mysql/crear.sql](mysql/crear.sql). Para tener uno propio, `docker compose up -d mysql` crea también la red `drinktrack_default`.
2. En AppConfig, crea el proyecto `drinktrack`, publica estos valores en `prod` y crea ahí una API key de lectura:

   | Clave | Tipo | Valor |
   | --- | --- | --- |
   | `ConnectionStrings:DrinkTrack` | Secreto | `Server=mysql;Database=drinktrack;User ID=drinktrack;Password=<contraseña>` |
   | `DrinkTrack:MasterKey` | Secreto | `openssl rand -base64 32` |
   | `DrinkTrack:PublicUrl` | Texto | `https://drinktrack.example.com/` |
   | `DrinkTrack:Proxies` | JSON | `["172.16.0.0/12"]` |
   | `DrinkTrack:Sso:Authority` | Texto | `https://sso.example.com/` |
   | `DrinkTrack:Sso:ClientId` | Texto | `drinktrack` |
   | `DrinkTrack:Sso:ClientSecret` | Secreto | El del cliente registrado en el SSO |
   | `DrinkTrack:Sso:CaCertificate` | Texto | Solo si el certificado del SSO es de una autoridad propia: el de ella, en base64 y en una línea |
   | `DrinkTrack:Drop:Url` | Texto | Opcional. Inicio de Drop, con https: `https://drop.example.com/`. Sin él no se ofrecen las fotos |
   | `DrinkTrack:Drop:CaCertificate` | Texto | Solo si el certificado de Drop es de una autoridad propia, igual que el del SSO |
   | `DrinkTrack:NightCutoffHour` | Número | Opcional. Hora de Madrid a la que empieza otra jornada; 6 si no se indica |

3. Añade la aplicación a `aplicaciones.json` de ZeroDeployer, con la key en su `.env`. En `Redes`, la red en la que esté MySQL:

   ```json
   {
     "Nombre": "drinktrack", "Repositorio": "OFM24/DrinkTrack-OFM", "TokenGit": "${GIT_TOKEN}",
     "Dominios": [ "drinktrack.example.com" ], "Redes": [ "drinktrack_default" ], "SaludTimeoutSegundos": 90, "EsperarTests": true,
     "AppConfigUrl": "https://config.example.com", "AppConfigKey": "${DRINKTRACK_APPCONFIG_KEY}"
   }
   ```

Un cambio en AppConfig se aplica en el siguiente despliegue. Durante unos segundos conviven dos versiones con la misma base de datos: los scripts nuevos deben servir para las dos.

## Cómo se calcula

| Dato | Regla |
| --- | --- |
| Gramos de alcohol | ml × graduación × 0,789. Una UBE son 10 g |
| Puntos | Dos por UBE, redondeando, entre 1 y 10 por unidad. Un administrador puede poner otros |
| Jornada | Cambia a las 6 de la mañana en Madrid: las 02:30 del domingo son la noche del sábado |
| Desempate del ranking | Menos consumiciones, después más jornadas y después quien llegó antes a esos puntos |
| Alcalde | Quien más puntos lleva en el local en los últimos 90 días. A igualdad, sigue el que estaba. Las casas no tienen |
| Coincidir una noche | En el mismo local, evento o ronda, no solo salir el mismo día |
| Balance de rondas | Bebidas pagadas a otros menos las recibidas. Le toca a quien tenga el saldo más bajo |
| Racha | Días seguidos y fines de semana seguidos. Solo se anuncian los fines de semana: 4, 8, 12, 26 y 52 |

Cada consumición guarda cómo era la bebida: cambiar el catálogo no altera los puntos ya ganados.

El catálogo inicial recoge lo que más se bebe en España según la [encuesta del Ministerio de Sanidad](https://www.sanidad.gob.es/va/estadEstudios/estadisticas/encuestaSaludEspana/ResumenEjecutivo_MONOGRAF1.pdf), en los [formatos habituales](https://www.theolivepress.es/spain-news/2022/08/05/this-helpful-map-shows-you-how-to-order-a-beer-in-spain/). Las UBE siguen las [tablas del ministerio](https://www.sanidad.gob.es/areas/promocionPrevencion/alcohol/documentosTecnicos/docs/ConsumoAlcohol_cuantoconsumo.pdf). Tamaños, graduaciones y precios son orientativos: cámbialos a los de tu zona.

## Fotos

El navegador habla solo con DrinkTrack, y DrinkTrack con la [API de aplicaciones de Drop](https://github.com/OFM24/Drop-OFM/blob/main/docs/api-aplicaciones.md), identificándose él y no el usuario. Hacen falta dos cosas:

1. En el SSO, `drop` entre las audiencias de DrinkTrack: `Audiencias` en `Sso:Clientes`, o la casilla de Drop en la ficha de la aplicación.
2. `DrinkTrack:Drop:Url`.

- Una por bebida, de hasta 50 MB, en JPEG, PNG, WebP o HEIC. La pone, la cambia y la quita quien se la tomó.
- **Solo se enseñan versiones sin la ubicación.** El original queda en Drop y DrinkTrack no lo entrega.
- Al borrar la bebida o anular la ronda se borra también su foto, en un minuto como mucho. Si Drop no responde, se queda apuntada y se borra cuando vuelva.
- Si Drop se cae, todo lo demás sigue funcionando.
- Si hay un nginx delante, sube el límite de las peticiones: `client_max_body_size 51m`.

## Quién ve qué

- **Todos los que tienen acceso** ven el ranking y la actividad generales: quién ha tomado qué y dónde.
- **Un grupo** (su ranking, su actividad, sus rondas y sus eventos) solo existe para sus miembros. En la actividad general no sale el nombre de sus eventos.
- **Una casa** aparece a los demás como «Una casa», y su ubicación no se guarda.
- **Las fotos** las ve quien ve la bebida, es decir, todos los que tienen acceso. También las hechas en una casa: se sabe que es «Una casa», pero la foto enseña lo que enseñe.
- **Precios, gasto y aviso personal** solo los ve cada uno.

## Panel

Está en `web/`: React, TypeScript y Vite, con los componentes de UI-OFM, que van dentro del repositorio (`web/vendor`). La imagen de Docker lo compila y lo sirve la propia API.

```bash
cd web && npm ci
npm run build   # lo deja en src/DrinkTrack.Api/wwwroot, que no se guarda en git
npm run dev     # con recarga al guardar; la API, aparte, en http://localhost:5290
npm test
```

Los tipos salen de la API. Si la cambias, un test avisa de que el panel se ha quedado atrás:

```bash
ACTUALIZAR_CONTRATO=1 dotnet test tests/DrinkTrack.Api.Tests --filter El_panel_conoce_el_contrato_actual
cd web && npm run tipos-api && npm run tipos
```

## Tests

```bash
dotnet test tests/DrinkTrack.Tests      # dominio y arquitectura, sin nada más
dotnet test tests/DrinkTrack.Api.Tests  # API completa; usa Docker para MySQL 8.4
```

Para usar otro servidor MySQL, define `DRINKTRACK_TEST_MYSQL` con una cadena de conexión sin base de datos.

## Formato

La CI lo comprueba. Para aplicarlo:

```bash
dotnet tool restore && dotnet csharpier format src tests
cd web && npm run formato
```

## Licencias

Tipografías Archivo, Nunito, JetBrains Mono y Space Grotesk (OFL) e iconos Lucide (ISC).
