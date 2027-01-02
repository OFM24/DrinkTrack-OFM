# Diseño

## Capas

Hexagonal: las dependencias van siempre hacia el dominio. Un test falla si alguna se invierte, y otro, si la API usa un puerto de persistencia sin pasar por un caso de uso.

| Proyecto | Contenido | Depende de |
| --- | --- | --- |
| `DrinkTrack.Domain` | Agregados, objetos de valor, servicios de dominio, eventos y puertos de persistencia | Nada |
| `DrinkTrack.Application` | Casos de uso, manejadores de eventos y el puerto de las fotos (`IPhotoStorage`) | `Domain` |
| `Artifact.DrinkTrack.MySql` | Artefacto SQL: scripts de esquema y datos (DbUp) y repositorios (EF Core) | `Domain` |
| `DrinkTrack.Api` | Entrada web: endpoints, acceso con el SSO, mantenimiento periódico, fotos en Drop (`DropPhotos`) y panel | Todos |

## Dominio

| Agregado | Contiene | Reglas principales |
| --- | --- | --- |
| `Participant` | `PersonalLimits`, `StreakInfo` | Uno por `CoreUserId`. El aviso personal nunca bloquea |
| `Group` | `GroupMember` | Se entra con el código. Siempre tiene un administrador; al irse el último, se borra |
| `Drink` | `DrinkFormat` | Se archiva, no se borra. Los puntos salen del alcohol salvo que los ponga un administrador |
| `Venue` | `GeoCoordinates` | Único por nombre y localidad normalizados. Una casa es de quien la creó y no guarda coordenadas |
| `Mayoralty` | | Un alcalde vigente por local; los anteriores quedan en el historial |
| `DrinkingEvent` | `EventParticipant`, `EventSummary` | 31 días como mucho. Cerrado, ya no cambia |
| `Consumption` | Copia de la bebida, `Reaction`, `ConsumptionPhoto` | De 1 a 10 unidades, sin fechas futuras ni de hace más de un año. Solo la cambia quien la tomó. Cuenta para un evento si está en marcha y en él está quien bebe |
| `Round` | `RoundRecipient` | Al menos otra persona, y todas del grupo o del evento. Se anula entera durante 12 horas |
| `ParticipantAchievement` | | Una vez por logro, o por evento en el MVP. No se retira |
| `RankingLeadership` | | El líder de cada mes, entre todos y en cada grupo |

**Objetos de valor:** `CoreUserId`, `Points`, `VolumeMl`, `AlcoholPercentage`, `AlcoholMetrics`, `Money`, `GeoCoordinates`, `NormalizedVenueName`, `LogicalNightDate`, `NightRange`, `PersonalLimits` y `StreakInfo`. Ninguno puede existir con un valor no válido. `DrinkCategory`, `ReactionType` y `TimePeriod` son enumeraciones.

**Servicios:** `AlcoholMetricsService`, `PersonalLimitsService`, `RankingDomainService`, `VenueMayorService`, `StreakCalculatorService`, `RoundBalanceService`, `RoundGuestsService`, `AchievementEvaluationService`, `HeadToHeadComparisonService`, `WrappedSummaryService`, `QuickSuggestionService`, `NightRoute` y `DoubleTapGuard`. Son funciones puras. Las que echan cuentas miran `ConsumptionFact`, una vista ligera de cada consumición.

### Eventos

Se atienden en la misma transacción que el cambio que los provoca, y juntos: una ronda de diez recalcula el alcalde del bar una vez.

| Evento | Efecto |
| --- | --- |
| `ConsumptionRecorded` | Rachas, alcalde del local, líder del mes y logros |
| `ConsumptionCorrected`, `ConsumptionDeleted` | Lo mismo, también para el local y la jornada de antes. Los logros ya conseguidos se quedan |
| `PhotoDiscarded` | Anota la foto para borrarla de Drop |
| `RoundRecorded` | Logros de quien invita |
| `DrinkingEventClosed` | Logro de MVP y aviso en la actividad |
| `VenueMayorChanged`, `RankingLeaderChanged`, `AchievementUnlocked`, `StreakMilestoneReached` | Aviso en la actividad |

El aviso personal no necesita evento: se calcula al leer y va en la respuesta de cada consumición.

### De una en una

El doble toque, el alcalde y el líder dependen de lo que otra persona pueda estar apuntando en ese mismo instante. Tampoco basta con mirar solo lo propio para que un grupo tenga siempre un administrador, o para borrarlo al irse el último. Por eso todo lo que cambia consumiciones, rondas, eventos o los miembros de un grupo pasa por `IUnitOfWork.InTurnAsync`: bloquea la única fila de `turns` antes de leer nada y la suelta al confirmar. Cada turno dura unos milisegundos: la respuesta se monta después de confirmar, y la revisión de los alcaldes pide uno por local. También vale entre las dos versiones que conviven durante un despliegue.

### Fotos sin restos

El archivo está en Drop y la consumición aquí, así que no hay una transacción que abarque las dos cosas. Por eso la foto se apunta en `discarded_photos` **antes** de enviarla, con media hora de margen, como si sobrara. Al ponerla en la consumición se quita de ahí, en la misma transacción. Si algo se corta en medio (el móvil, Drop o esta aplicación), el mantenimiento la borra al cumplirse el plazo. Cambiarla, quitarla o borrar la consumición la vuelve a apuntar. Borrar en Drop se puede repetir, así que da igual que se pierda la respuesta.

### Lo que pasa solo con el tiempo

`MaintenanceWorker` cierra cada minuto los eventos que han terminado y revisa cada hora los alcaldes, porque los puntos de hace más de 90 días dejan de contar aunque nadie apunte nada. También borra de Drop las fotos que sobran.

## Base de datos

`drinktrack` es independiente de `CORE`. El único enlace es `participants.core_user_id`, que es `usuarios.Guid` y llega en el `sub` del token. No hay clave foránea entre las dos porque pueden estar en servidores distintos.

```mermaid
erDiagram
    CORE_usuarios ||..o| participants : "Guid = core_user_id"
    participants ||--o{ access_sessions : ""
    drinking_groups ||--|{ group_members : ""
    participants ||--o{ group_members : ""
    drinks ||--|{ drink_formats : ""
    participants ||--o{ consumptions : ""
    drink_formats ||--o{ consumptions : ""
    venues |o--o{ consumptions : ""
    drinking_events |o--o{ consumptions : ""
    rounds |o--o{ consumptions : ""
    consumptions ||--o{ reactions : ""
    consumptions ||--o| consumption_photos : ""
    rounds ||--|{ round_recipients : ""
    drinking_groups |o--o{ drinking_events : ""
    drinking_events ||--o{ event_participants : ""
    venues ||--o{ venue_mayors : ""
    achievements ||--o{ participant_achievements : ""
    participants ||--o{ participant_achievements : ""
    drinking_groups |o--o{ ranking_leaders : ""
    participants |o--o{ notices : ""
```

Reglas que están también en la base de datos: un nombre por bebida y formato, una clave por local, un alcalde vigente por local, un líder por mes y ámbito, una reacción por persona y un logro por contexto.

Los scripts están en `src/Artifact.DrinkTrack.MySql/Migrations/Scripts` y se pueden repetir: no duplican el catálogo ni deshacen lo que cambie un administrador. No modifiques uno ya aplicado: añade otro con el número siguiente.

## Panel

- **Optimista:** lo que se apunta aparece antes de que conteste el servidor (`apuntar/optimista.ts`). Si falla, se quita y se dice por qué. Después sale nueve segundos con «Detalles» y «Deshacer».
- **Doble toque:** el segundo toque se ignora mientras viaja el primero. Si llega al servidor en menos de 15 segundos, contesta 409 y el panel pregunta si es otra más.
- **Actividad:** se renueva cada 20 segundos.
