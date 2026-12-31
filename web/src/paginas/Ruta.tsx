import { Boton, Campo, Cifras, Dialogo, Etiqueta, Icono, Lista, Vacio, avisar, numero, useDialogo } from '@ofm24/ui';
import { useQuery, useSuspenseQuery } from '@tanstack/react-query';
import { useState } from 'react';
import { Link, useParams } from 'react-router';
import type { StopView, VenueData, VenueType, VenueView } from '../api.gen';
import { Dibujo } from '../iconos';
import { api, consultas } from '../servidor';
import { useYo } from '../sesion';
import { SITIOS, contiene, hace, hora, jornada, leerNumero, plural, puntos, texto } from '../textos';
import { Posiciones, Titulo } from './comunes';

export function Ruta() {
  const { data: noches } = useSuspenseQuery(consultas.noches);
  const [elegida, setElegida] = useState('');
  const fecha = elegida || noches[0]?.date;
  return (
    <>
      <Titulo>Ruta de la noche</Titulo>
      {fecha ? (
        <>
          <Lista
            aria-label="Noche"
            opciones={noches.map(n => [n.date, `${jornada(n.date)} · ${puntos(n.points)}`] as const)}
            value={fecha}
            onChange={e => setElegida(e.target.value)}
          />
          <Camino fecha={fecha} />
        </>
      ) : (
        <Vacio>
          <p>Cuando apuntes algo con su local, aquí verás por dónde pasaste.</p>
        </Vacio>
      )}
      <Locales />
    </>
  );
}

function Camino({ fecha }: { fecha: string }) {
  const { data: r } = useQuery({ ...consultas.noche(fecha), placeholderData: previa => previa });
  if (!r)
    return (
      <p className="suave" role="status">
        Cargando…
      </p>
    );
  return (
    <section className="panel relleno bloque">
      <Cifras
        datos={[
          ['Paradas', r.stops.length],
          ['Bebidas', r.drinks],
          ['UBE', numero(r.standardUnits)],
          ['Puntos', r.points]
        ]}
      />
      <ol className="camino">
        {r.stops.map((p, i) => (
          <Parada key={i} p={p} />
        ))}
      </ol>
    </section>
  );
}

function Parada({ p }: { p: StopView }) {
  const nombre = p.venueName ?? 'Sin local';
  return (
    <li>
      <span className="suave pequeno">
        {hora(p.from)}
        {hora(p.to) !== hora(p.from) && ` – ${hora(p.to)}`}
      </span>
      <strong>{p.venueId && !p.isPrivate ? <Link to={`/locales/${p.venueId}`}>{nombre}</Link> : nombre}</strong>
      <span>
        {p.drinks.join(', ')} <span className="suave">+{p.points}</span>
      </span>
    </li>
  );
}

function Locales() {
  const { data: locales } = useSuspenseQuery(consultas.locales);
  const [buscado, setBuscado] = useState('');
  const [todos, setTodos] = useState(false);
  const visibles = locales.filter(l => contiene(`${l.name} ${l.locality ?? ''}`, buscado));
  const mostrados = todos || buscado ? visibles : visibles.slice(0, 10);
  return (
    <>
      <h2>Locales</h2>
      {locales.length === 0 ? (
        <p className="suave">Los sitios se crean al apuntar una bebida.</p>
      ) : (
        <>
          <input
            type="search"
            aria-label="Buscar un local"
            placeholder="Buscar un local"
            value={buscado}
            onChange={e => setBuscado(e.target.value)}
          />
          <ul className="panel lista">
            {mostrados.map(l => (
              <EnLista key={l.id} l={l} />
            ))}
          </ul>
          {mostrados.length === 0 && <p className="suave">Ninguno se llama así.</p>}
          {mostrados.length < visibles.length && (
            <div>
              <Boton onClick={() => setTodos(true)}>Ver los {visibles.length}</Boton>
            </div>
          )}
        </>
      )}
    </>
  );
}

function EnLista({ l }: { l: VenueView }) {
  const detalle = [SITIOS[l.type], l.locality, l.visits > 0 && plural(l.visits, 'visita')].filter(Boolean).join(' · ');
  return (
    <li>
      <Link className="fila-enlace" to={`/locales/${l.id}`}>
        <span>
          <strong>{l.name}</strong>
          <span className="suave pequeno bloque-linea">{detalle}</span>
        </span>
        {l.archived ? (
          <Etiqueta>Archivado</Etiqueta>
        ) : (
          l.mayor && (
            <span className="alcalde">
              <Dibujo nombre="corona" />
              {l.mayor.person.alias}
            </span>
          )
        )}
      </Link>
    </li>
  );
}

export function Local() {
  const { id = '' } = useParams();
  const { data: d } = useSuspenseQuery(consultas.local(id));
  const yo = useYo();
  const [dialogo, abrir] = useDialogo();
  const l = d.venue;
  const archivar = async () => {
    await api('PUT', `/locales/${l.id}/archivado`, { archived: !l.archived });
    avisar(l.archived ? 'Recuperado.' : 'Archivado: ya no se ofrece al apuntar.');
  };
  return (
    <>
      <Titulo volver="/ruta" extra={l.canEdit && <Boton onClick={() => abrir(<Editar local={l} />)}>Editar</Boton>}>
        {l.name}
      </Titulo>
      <p className="suave">
        {[SITIOS[l.type], l.locality, l.visits > 0 ? `has estado ${plural(l.visits, 'noche')}` : 'no has estado', l.archived && 'archivado']
          .filter(Boolean)
          .join(' · ')}
      </p>
      {l.latitude !== null && (
        <p>
          <a
            href={`https://www.openstreetmap.org/?mlat=${l.latitude}&mlon=${l.longitude}#map=18/${l.latitude}/${l.longitude}`}
            target="_blank"
            rel="noreferrer"
          >
            Ver en el mapa
          </a>
        </p>
      )}
      {l.mayor && (
        <section className="panel tarjeta">
          <h2>
            <Dibujo nombre="corona" /> {l.mayor.person.id === yo.id ? 'Mandas tú' : `Manda ${l.mayor.person.alias}`}
          </h2>
          <p>
            {puntos(l.mayor.points)} en los últimos {d.windowDays} días. Alcalde desde{' '}
            {hace(l.mayor.since) === 'ahora' ? 'ahora mismo' : hace(l.mayor.since)}.
          </p>
        </section>
      )}
      {d.ranking.length > 0 && (
        <>
          <h2>Últimos {d.windowDays} días</h2>
          <Posiciones filas={d.ranking} />
        </>
      )}
      {d.mayors.length > 1 && (
        <>
          <h2>Alcaldes</h2>
          <ul className="panel lista">
            {d.mayors.map((m, i) => (
              <li key={i} className="fila">
                <span className="crece corto">{m.person.alias}</span>
                <span className="suave pequeno">
                  {hace(m.since)}
                  {m.until === null && ' · vigente'}
                </span>
              </li>
            ))}
          </ul>
        </>
      )}
      {yo.isAdmin && (
        <div>
          <Boton variante={l.archived ? 'enlace' : 'peligro'} onClick={archivar}>
            {l.archived ? 'Recuperar' : 'Archivar'}
          </Boton>
        </div>
      )}
      {dialogo}
    </>
  );
}

function Editar({ local: l }: { local: VenueView }) {
  const grados = (datos: FormData, nombre: string) => {
    const escrito = texto(datos, nombre);
    const n = leerNumero(escrito.replace('-', ''), 'La coordenada');
    return n !== null && escrito.startsWith('-') ? -n : n;
  };
  const guardar = (datos: FormData) =>
    api('PUT', `/locales/${l.id}`, {
      name: texto(datos, 'nombre'),
      type: texto(datos, 'tipo') as VenueType,
      locality: texto(datos, 'localidad') || null,
      latitude: grados(datos, 'latitud'),
      longitude: grados(datos, 'longitud')
    } satisfies VenueData);
  return (
    <Dialogo titulo="Editar el local" boton="Guardar" enviar={guardar}>
      <Campo texto="Nombre">
        <input name="nombre" required maxLength={80} defaultValue={l.name} />
      </Campo>
      <div className="campos">
        <Campo texto="Tipo">
          <Lista name="tipo" opciones={SITIOS} defaultValue={l.type} />
        </Campo>
        <Campo texto="Localidad">
          <input name="localidad" maxLength={60} defaultValue={l.locality ?? ''} />
        </Campo>
      </div>
      <details>
        <summary>
          <Icono nombre="editar" /> Coordenadas
        </summary>
        <div className="campos">
          <Campo texto="Latitud">
            <input name="latitud" defaultValue={l.latitude ?? ''} />
          </Campo>
          <Campo texto="Longitud">
            <input name="longitud" defaultValue={l.longitude ?? ''} />
          </Campo>
        </div>
      </details>
    </Dialogo>
  );
}
