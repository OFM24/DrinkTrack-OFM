import { Boton, Campo, Cifras, Dialogo, Etiqueta, Icono, Lista, Vacio, avisar, numero, useDialogo } from '@ofm24/ui';
import { useQuery, useSuspenseQuery } from '@tanstack/react-query';
import { Link, useNavigate, useParams } from 'react-router';
import type { EventData, EventView } from '../api.gen';
import { Actividad } from '../apuntar/Actividad';
import { Confirmar } from '../dialogos';
import { Dibujo } from '../iconos';
import { api, consultas } from '../servidor';
import { ESTADOS, deCampo, fechaHora, paraCampo, plural, puntos, texto } from '../textos';
import { Pestanas, Posiciones, Titulo } from './comunes';
import { Balance } from './Grupos';

export function Eventos() {
  const { data: eventos } = useSuspenseQuery(consultas.eventos);
  const [dialogo, abrir] = useDialogo();
  return (
    <>
      <Pestanas />
      <Titulo
        extra={
          <Boton variante="principal" onClick={() => abrir(<Editar />)}>
            <Icono nombre="mas" />
            Crear evento
          </Boton>
        }
      >
        Eventos
      </Titulo>
      {eventos.length === 0 ? (
        <Vacio>
          <p>Crea uno para unas fiestas, una cena o una escapada. Mientras dure, lo que apuntéis contará para él sin hacer nada más.</p>
        </Vacio>
      ) : (
        <ul className="panel lista">
          {eventos.map(e => (
            <li key={e.id}>
              <Link className="fila-enlace" to={`/eventos/${e.id}`}>
                <span>
                  <strong>{e.name}</strong>
                  <span className="suave pequeno bloque-linea">
                    {fechaHora(e.startsAt)} · {plural(e.participants.length, 'persona')}
                    {e.groupName && ` · ${e.groupName}`}
                  </span>
                </span>
                <Etiqueta fuerte={e.status === 'Active'}>{ESTADOS[e.status]}</Etiqueta>
              </Link>
            </li>
          ))}
        </ul>
      )}
      {dialogo}
    </>
  );
}

export function Evento() {
  const { id = '' } = useParams();
  const { data: e } = useSuspenseQuery(consultas.evento(id));
  const { data: filas } = useQuery(consultas.ranking({ evento: id }, 'AllTime', ''));
  const [dialogo, abrir] = useDialogo();
  const s = e.summary;
  const hacer = (accion: string, dicho: string) => async () => {
    await api('POST', `/eventos/${id}/${accion}`);
    avisar(dicho);
  };
  return (
    <>
      <Titulo volver="/eventos">{e.name}</Titulo>
      <p className="suave">
        {fechaHora(e.startsAt)} – {fechaHora(e.endsAt)}
        {e.groupName && ` · ${e.groupName}`} · {ESTADOS[e.status]}
      </p>
      {e.status !== 'Closed' && (
        <div className="fila">
          {e.joined ? (
            <Boton onClick={hacer('salir', 'Ya no estás en el evento.')}>Salirme</Boton>
          ) : (
            <Boton variante="principal" onClick={hacer('apuntarse', 'Apuntado: lo que tomes contará para el evento.')}>
              Apuntarme
            </Boton>
          )}
          {e.canManage && <Boton onClick={() => abrir(<Editar evento={e} />)}>Editar</Boton>}
          {e.canManage && e.status === 'Active' && (
            <Boton
              onClick={() =>
                abrir(
                  <Confirmar
                    titulo="Cerrar el evento"
                    texto="Se calcula el resumen y ya no contará nada más. No se puede volver a abrir."
                    boton="Cerrar evento"
                    enviar={hacer('cerrar', 'Evento cerrado.')}
                  />
                )
              }
            >
              Cerrar ahora
            </Boton>
          )}
        </div>
      )}
      {e.status === 'Active' && e.joined && <p className="panel aviso">Estás dentro: lo que apuntes cuenta para este evento.</p>}
      {s && (
        <section className="panel tarjeta bloque">
          <h2>
            {s.mvp ? (
              <>
                <Dibujo nombre="corona" /> MVP: {s.mvp.alias}
              </>
            ) : (
              'Nadie apuntó nada'
            )}
          </h2>
          {s.mvp && (
            <>
              <p>{puntos(s.mvpPoints)}</p>
              <Cifras
                datos={[
                  ['Consumiciones', s.drinks],
                  ['Litros', numero(s.liters)],
                  ['UBE', numero(s.standardUnits)],
                  ['Participantes', s.participants],
                  !!s.starDrink && ['Bebida estrella', s.starDrink],
                  s.peakHour !== null && ['Hora pico', `${s.peakHour}:00`],
                  !!s.topVenue && ['Bar más visitado', s.topVenue]
                ]}
              />
            </>
          )}
        </section>
      )}
      {filas && filas.length > 0 && (
        <>
          <h2>Clasificación</h2>
          <Posiciones filas={filas} />
        </>
      )}
      <Balance ambito={{ evento: id }} />
      <h2>Participantes</h2>
      <p>{e.participants.map(p => p.alias).join(', ') || 'Nadie todavía.'}</p>
      <h2>Actividad</h2>
      <Actividad ambito={{ evento: id }} />
      {dialogo}
    </>
  );
}

function Editar({ evento: e }: { evento?: EventView }) {
  const { data: grupos = [] } = useQuery(consultas.grupos);
  const { data: inicio } = useQuery(consultas.inicio);
  const navegar = useNavigate();
  const guardar = async (datos: FormData) => {
    const cuerpo: EventData = {
      name: texto(datos, 'nombre'),
      startsAt: deCampo(texto(datos, 'inicio')),
      endsAt: deCampo(texto(datos, 'fin')),
      groupId: e ? e.groupId : texto(datos, 'grupo') || null
    };
    const guardado = await api<EventView>(e ? 'PUT' : 'POST', e ? `/eventos/${e.id}` : '/eventos', cuerpo);
    if (!e) void navegar(`/eventos/${guardado.id}`);
  };
  const ahora = new Date();
  return (
    <Dialogo titulo={e ? 'Editar el evento' : 'Crear un evento'} boton="Guardar" enviar={guardar}>
      <Campo texto="Nombre">
        <input name="nombre" required maxLength={80} autoComplete="off" placeholder="Fiestas del pueblo" defaultValue={e?.name} />
      </Campo>
      <div className="campos anchos">
        <Campo texto="Empieza">
          <input type="datetime-local" name="inicio" required defaultValue={paraCampo(e ? new Date(e.startsAt) : ahora)} />
        </Campo>
        <Campo texto="Termina">
          <input
            type="datetime-local"
            name="fin"
            required
            defaultValue={paraCampo(e ? new Date(e.endsAt) : new Date(ahora.getTime() + 8 * 3600e3))}
          />
        </Campo>
      </div>
      {!e && (
        <Campo texto="Quién lo ve">
          <Lista
            key={grupos.length}
            name="grupo"
            opciones={[['', 'Todos los que usan DrinkTrack'], ...grupos.map(g => [g.id, `Solo ${g.name}`] as const)]}
            defaultValue={inicio?.defaultGroupId ?? grupos[0]?.id ?? ''}
          />
        </Campo>
      )}
    </Dialogo>
  );
}
