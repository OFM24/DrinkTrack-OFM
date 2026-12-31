import { Lista, Vacio, clases, numero } from '@ofm24/ui';
import { useQuery, useSuspenseQuery } from '@tanstack/react-query';
import { useNavigate, useParams } from 'react-router';
import type { HeadToHeadView, SideView } from '../api.gen';
import { consultas } from '../servidor';
import { useYo } from '../sesion';
import { CATEGORIAS, plural } from '../textos';
import { Titulo } from './comunes';

const MARCAS: readonly (readonly [string, (l: SideView) => number])[] = [
  ['Puntos', l => l.points],
  ['Consumiciones', l => l.drinks],
  ['Noches', l => l.nights],
  ['Rondas pagadas al otro', l => l.roundsPaidToOther],
  ['Eventos ganados', l => l.eventsWon]
];

function coincidencias({ sharedNights, sharedVenues }: HeadToHeadView) {
  if (sharedNights === 0) return 'Aún no habéis coincidido.';
  const donde = sharedVenues.length ? `, en ${new Intl.ListFormat('es').format(sharedVenues)}` : '';
  return `Habéis coincidido ${plural(sharedNights, 'noche')}${donde}.`;
}

export function CaraACara() {
  const { id = '' } = useParams();
  const { data: personas } = useSuspenseQuery(consultas.personas);
  const { data: c } = useQuery({ ...consultas.caraACara(id), enabled: !!id });
  const yo = useYo();
  const navegar = useNavigate();
  const otras = personas.filter(p => p.id !== yo.id);
  if (otras.length === 0)
    return (
      <>
        <Titulo volver="/perfil">Cara a cara</Titulo>
        <Vacio>
          <p>Aún no hay nadie más con quien compararte.</p>
        </Vacio>
      </>
    );
  return (
    <>
      <Titulo volver="/perfil">Cara a cara</Titulo>
      <Lista
        aria-label="Compararme con"
        opciones={[['', 'Elige a alguien'], ...otras.map(p => [p.id, p.alias] as const)]}
        value={id}
        onChange={e => void navegar(e.target.value ? `/cara-a-cara/${e.target.value}` : '/cara-a-cara', { replace: true })}
      />
      {c && (
        <>
          <table className="versus panel">
            <thead>
              <tr>
                <th scope="col">Tú</th>
                <td />
                <th scope="col">{c.other.person.alias}</th>
              </tr>
            </thead>
            <tbody>
              {MARCAS.map(([nombre, de]) => {
                const [a, b] = [de(c.me), de(c.other)];
                return (
                  <tr key={nombre}>
                    <td className={clases(a > b && 'gana')}>{numero(a)}</td>
                    <th scope="row">{nombre}</th>
                    <td className={clases(b > a && 'gana')}>{numero(b)}</td>
                  </tr>
                );
              })}
              <tr>
                <td>{c.me.favoriteDrink ?? '–'}</td>
                <th scope="row">Bebida favorita</th>
                <td>{c.other.favoriteDrink ?? '–'}</td>
              </tr>
              <tr>
                <td>{c.me.topCategory ? CATEGORIAS[c.me.topCategory] : '–'}</td>
                <th scope="row">Lo suyo es</th>
                <td>{c.other.topCategory ? CATEGORIAS[c.other.topCategory] : '–'}</td>
              </tr>
            </tbody>
          </table>
          <p>{coincidencias(c)}</p>
        </>
      )}
    </>
  );
}
