import { Boton, Icono, Lista, clases, numero } from '@ofm24/ui';
import { useSuspenseQuery } from '@tanstack/react-query';
import type { ReactNode } from 'react';
import { Link, NavLink } from 'react-router';
import type { LimitLevel, LimitView, RankingRow } from '../api.gen';
import { Dibujo } from '../iconos';
import { consultas } from '../servidor';
import { euros, plural, puntos } from '../textos';

/** Ranking, eventos y grupos comparten sitio en el menú de abajo: aquí se cambia entre ellos. */
export const Pestanas = () => (
  <nav className="pestanas solo-movil" aria-label="Ranking y eventos">
    <NavLink to="/ranking">Ranking</NavLink>
    <NavLink to="/eventos" end>
      Eventos
    </NavLink>
    <NavLink to="/grupos" end>
      Grupos
    </NavLink>
  </nav>
);

export const Titulo = ({ volver, children, extra }: { volver?: string; children: ReactNode; extra?: ReactNode }) => (
  <div className="fila">
    {volver && (
      <Link className="atras" to={volver} aria-label="Volver">
        <Icono nombre="volver" />
      </Link>
    )}
    <h1 className="crece titular">{children}</h1>
    {extra}
  </div>
);

/** El grupo elegido se recuerda: casi siempre se mira el mismo. Vacío, todos. */
export function ElegirGrupo({ valor, alCambiar }: { valor: string; alCambiar: (id: string) => void }) {
  const { data: grupos } = useSuspenseQuery(consultas.grupos);
  return grupos.length === 0 ? null : (
    <Lista
      aria-label="De quién"
      opciones={[['', 'Todos'], ...grupos.map(g => [g.id, g.name] as const)]}
      value={valor}
      onChange={e => alCambiar(e.target.value)}
    />
  );
}

export function Opciones<T extends string>({
  nombre,
  opciones,
  valor,
  alCambiar
}: {
  nombre: string;
  opciones: Readonly<Record<T, string>>;
  valor: T | null;
  alCambiar: (v: T) => void;
}) {
  return (
    <div className="chips deslizable" role="group" aria-label={nombre}>
      {(Object.keys(opciones) as T[]).map(o => (
        <Boton key={o} className={clases('chip', valor === o && 'elegido')} aria-pressed={valor === o} onClick={() => alCambiar(o)}>
          {opciones[o]}
        </Boton>
      ))}
    </div>
  );
}

const distancia = (f: RankingRow) => (f.gap === 0 ? 'empata con quien va delante' : `a ${puntos(f.gap)} del ${f.position - 1}.º`);

export const Posiciones = ({ filas }: { filas: readonly RankingRow[] }) => (
  <ol className="panel lista posiciones">
    {filas.map(f => (
      <li key={f.person.id} className={clases(f.isMe && 'yo')}>
        <span className="puesto">
          {f.position === 1 ? (
            <>
              <Dibujo nombre="corona" />
              <span className="oculto">1</span>
            </>
          ) : (
            f.position
          )}
        </span>
        <div className="crece">
          <strong>
            {f.person.alias}
            {f.isMe && ' (tú)'}
          </strong>
          <p className="suave pequeno">
            {plural(f.drinks, 'consumición', 'consumiciones')}
            {f.favoriteDrink && ` · ${f.favoriteDrink}`}
            {f.position > 1 && ` · ${distancia(f)}`}
          </p>
        </div>
        <span className="total">{numero(f.points)}</span>
      </li>
    ))}
  </ol>
);

const CERCANIA: Record<LimitLevel, string> = { Ok: '', Near: ': te estás acercando', Over: ': has pasado tu aviso' };

/** El aviso que se pone cada uno. Discreto, y sin él no sale nada. */
export function Aviso({ limite: l }: { limite: LimitView }) {
  if (!l.level) return null;
  const partes = [
    l.unitsLimit !== null && `${numero(l.units)} de ${numero(l.unitsLimit)} UBE`,
    l.budget !== null && `${euros(l.spent)} de ${euros(l.budget)}`
  ].filter(Boolean);
  return (
    <div className={clases('limite', l.level !== 'Ok' && 'cerca')}>
      {l.level !== 'Ok' && <Icono nombre="alerta" />}
      <span>
        {partes.join(' · ')} {l.period === 'Week' ? 'esta semana' : 'esta noche'}
        {CERCANIA[l.level]}
      </span>
    </div>
  );
}
