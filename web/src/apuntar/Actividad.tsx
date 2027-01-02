import { Boton, Icono, Menu, Vacio, avisar, clases, mensajeDe, useDialogo } from '@ofm24/ui';
import { useInfiniteQuery, useQueryClient } from '@tanstack/react-query';
import { Fragment, type ReactNode } from 'react';
import { Link } from 'react-router';
import type { ConsumptionView, NoticeView, ReactionType } from '../api.gen';
import { Confirmar } from '../dialogos';
import { Dibujo, IconoBebida } from '../iconos';
import { api, consultas, type Ambito } from '../servidor';
import { useYo } from '../sesion';
import { REACCIONES, hace, plural } from '../textos';
import { useApuntador } from './Apuntador';
import { Fotos, PonerFoto } from './Foto';
import { esProvisional, ponerReacciones, reaccionar } from './optimista';

export type Entrada =
  | { tipo: 'una'; cuando: string; c: ConsumptionView }
  | { tipo: 'ronda'; cuando: string; todas: ConsumptionView[] }
  | { tipo: 'aviso'; cuando: string; n: NoticeView };

/** Mezcla consumiciones y avisos por fecha, y junta las de una misma ronda en una sola entrada. */
export function ordenar(consumiciones: readonly ConsumptionView[], avisos: readonly NoticeView[]): Entrada[] {
  const rondas = new Map<string, ConsumptionView[]>();
  const entradas: Entrada[] = [];
  for (const c of consumiciones) {
    if (!c.roundId) {
      entradas.push({ tipo: 'una', cuando: c.consumedAt, c });
      continue;
    }
    const ya = rondas.get(c.roundId);
    if (ya) {
      ya.push(c);
      continue;
    }
    const todas = [c];
    rondas.set(c.roundId, todas);
    entradas.push({ tipo: 'ronda', cuando: c.consumedAt, todas });
  }
  for (const n of avisos) entradas.push({ tipo: 'aviso', cuando: n.at, n });
  return entradas.sort((a, b) => Date.parse(b.cuando) - Date.parse(a.cuando)); // Estable: a igual hora, el orden de llegada.
}

export function Actividad({ ambito, vacio }: { ambito: Ambito; vacio?: ReactNode }) {
  const { data, error, hasNextPage, fetchNextPage, isPending } = useInfiniteQuery(consultas.actividad(ambito));
  const [dialogo, abrir] = useDialogo();
  if (isPending)
    return (
      <p className="suave" role="status">
        Cargando la actividad…
      </p>
    );
  if (!data)
    return (
      <p className="error" role="alert">
        {mensajeDe(error)}
      </p>
    );
  // Un aviso puede venir en dos páginas si cae justo en el corte.
  const avisos = [...new Map(data.pages.flatMap(p => p.notices).map(n => [n.id, n])).values()];
  const entradas = ordenar(
    data.pages.flatMap(p => p.consumptions),
    avisos
  );
  if (entradas.length === 0) return <Vacio>{vacio ?? <p>Aún no hay nada apuntado.</p>}</Vacio>;
  const anular = (id: string) =>
    abrir(
      <Confirmar
        titulo="Anular la ronda"
        texto="Se borra lo que se apuntó a cada persona."
        boton="Anular"
        enviar={() => api('DELETE', `/rondas/${id}`)}
      />
    );
  return (
    <>
      <ul className="panel lista actividad">
        {entradas.map(e => {
          if (e.tipo === 'aviso') return <Aviso key={e.n.id} n={e.n} />;
          if (e.tipo === 'ronda') return <Ronda key={e.todas[0]!.roundId} todas={e.todas} anular={anular} />;
          return <Una key={e.c.id} c={e.c} />;
        })}
      </ul>
      {hasNextPage && (
        <div>
          <Boton onClick={() => fetchNextPage()}>Ver más</Boton>
        </div>
      )}
      {dialogo}
    </>
  );
}

function Lugar({ c }: { c: ConsumptionView }) {
  const sitio = c.isVenuePrivate ? 'una casa' : <Link to={`/locales/${c.venueId}`}>{c.venueName}</Link>;
  return (
    <>
      {c.venueName && <> en {sitio}</>}
      {c.eventName && <span className="suave"> · {c.eventName}</span>}
    </>
  );
}

function Una({ c }: { c: ConsumptionView }) {
  const { corregir } = useApuntador();
  return (
    <li className={clases(esProvisional(c) && 'provisional')}>
      <IconoBebida categoria={c.category} />
      <div className="crece">
        <p>
          <strong>{c.isMine ? 'Tú' : c.person.alias}</strong> <span className="suave pequeno">{hace(c.consumedAt)}</span>
        </p>
        <p>
          {c.quantity > 1 && `${c.quantity} × `}
          {c.drinkName}, {c.formatName.toLowerCase()}
          <Lugar c={c} />
        </p>
        <Fotos de={[c]} />
        <Pie c={c} mia={c.isMine ? c : undefined} />
      </div>
      {c.isMine && !esProvisional(c) && (
        <Boton variante="solo" aria-label={`Corregir ${c.drinkName}`} onClick={() => corregir(c)}>
          <Icono nombre="editar" />
        </Boton>
      )}
    </li>
  );
}

function Ronda({ todas, anular }: { todas: ConsumptionView[]; anular: (id: string) => void }) {
  const yo = useYo();
  const { corregir } = useApuntador();
  const primera = todas[0]!;
  const mia = todas.find(c => c.isMine);
  const invita = primera.invitedBy;
  const invitoYo = invita?.id === yo.id;
  const otros = todas.filter(c => c.person.id !== invita?.id).map(c => (c.isMine ? 'ti' : c.person.alias));
  const acciones = [
    mia && { texto: 'Corregir la mía', icono: 'editar' as const, alPulsar: () => corregir(mia) },
    invitoYo && { texto: 'Anular la ronda', icono: 'borrar' as const, peligro: true, alPulsar: () => anular(primera.roundId!) }
  ];
  return (
    <li>
      <Dibujo nombre="personas" />
      <div className="crece">
        <p>
          <strong>{invitoYo ? 'Tú' : (invita?.alias ?? 'Alguien')}</strong>{' '}
          <span className="suave pequeno">{hace(primera.consumedAt)}</span>
        </p>
        <p>
          Ronda de {todas.length} × {primera.drinkName}, {primera.formatName.toLowerCase()}
          <Lugar c={primera} />, para {new Intl.ListFormat('es').format(otros)}
        </p>
        <Fotos de={todas} />
        <Pie c={primera} mia={mia} />
      </div>
      {(mia || invitoYo) && <Menu etiqueta="Más acciones de la ronda" opciones={acciones} />}
    </li>
  );
}

/** @param mia La que se ha tomado quien mira, si es una de estas: a esa se le puede poner foto. */
function Pie({ c, mia }: { c: ConsumptionView; mia: ConsumptionView | undefined }) {
  const cliente = useQueryClient();
  const { yoTambien } = useApuntador();
  if (esProvisional(c)) return <p className="suave pequeno">Guardando…</p>;
  const pulsar = async (tipo: ReactionType) => {
    const { reacciones, queda } = reaccionar(c.reactions, tipo);
    await ponerReacciones(cliente, c.id, reacciones);
    try {
      await api('PUT', `/consumiciones/${c.id}/reaccion`, { type: queda });
    } catch (error) {
      await ponerReacciones(cliente, c.id, c.reactions);
      avisar(mensajeDe(error), true);
    }
  };
  return (
    <div className="pie">
      {(Object.keys(REACCIONES) as ReactionType[]).map(tipo => {
        const [dibujo, nombre] = REACCIONES[tipo];
        const r = c.reactions.find(x => x.type === tipo);
        return (
          <button
            key={tipo}
            type="button"
            className={clases('reaccion', r?.mine && 'elegido')}
            aria-pressed={!!r?.mine}
            aria-label={`${nombre}${r ? `, ${r.count}` : ''}`}
            onClick={() => void pulsar(tipo)}
          >
            <span aria-hidden="true">{dibujo}</span>
            {r && <span>{r.count}</span>}
          </button>
        );
      })}
      {mia && !mia.photoId && <PonerFoto c={mia} />}
      {!mia && (
        <Boton
          className="tambien"
          onClick={() => {
            void yoTambien(c);
          }}
        >
          ¡Yo también! +1
        </Boton>
      )}
    </div>
  );
}

function Aviso({ n }: { n: NoticeView }) {
  const yo = useYo();
  const tu = n.person?.id === yo.id;
  const quien = tu ? 'Tú' : (n.person?.alias ?? 'Nadie');
  const antes = n.previous && <span className="suave"> Antes, {n.previous.id === yo.id ? 'tú' : n.previous.alias}.</span>;
  const textos: Record<NoticeView['kind'], ReactNode> = {
    Achievement: (
      <>
        <strong>{quien}</strong> {tu ? 'has' : 'ha'} conseguido el logro <strong>{n.achievementName}</strong>
        {n.eventName && ` en ${n.eventName}`}.
      </>
    ),
    Mayor: (
      <>
        <strong>{quien}</strong> {tu ? 'eres' : 'es'} alcalde de <strong>{n.venueName ?? 'un local'}</strong>.{antes}
      </>
    ),
    Leader: (
      <>
        <strong>{quien}</strong> {tu ? 'vas' : 'va'} en cabeza este mes{n.groupName ? ` en ${n.groupName}` : ''}.{antes}
      </>
    ),
    Streak: (
      <>
        <strong>{quien}</strong>: {plural(n.count ?? 0, 'fin de semana seguido', 'fines de semana seguidos')} saliendo.
      </>
    ),
    EventClosed: (
      <>
        Ha terminado {n.eventId ? <Link to={`/eventos/${n.eventId}`}>{n.eventName}</Link> : 'un evento'}
        {n.person && (
          <>
            . MVP: <strong>{tu ? 'tú' : quien}</strong>
          </>
        )}
        .
      </>
    )
  };
  const iconos: Partial<Record<NoticeView['kind'], ReactNode>> = {
    Mayor: <Dibujo nombre="corona" />,
    EventClosed: <Dibujo nombre="calendario" />
  };
  return (
    <li className="noticia">
      {iconos[n.kind] ?? <Icono nombre="trofeo" />}
      <p className="crece">
        <Fragment>{textos[n.kind]}</Fragment> <span className="suave pequeno">{hace(n.at)}</span>
      </p>
    </li>
  );
}
