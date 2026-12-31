import { Boton, Campo, Cifras, Dialogo, Icono, Lista, avisar, clases, useDialogo } from '@ofm24/ui';
import { useQuery, useSuspenseQuery } from '@tanstack/react-query';
import { Link, useOutletContext } from 'react-router';
import type { LimitPeriod, ProfileData } from '../api.gen';
import { Dibujo } from '../iconos';
import { api, consultas } from '../servidor';
import { escrito, fechaHora, leerNumero, texto } from '../textos';
import { Aviso, Titulo } from './comunes';

const ENLACES = [
  ['/cara-a-cara', 'Cara a cara', 'Compárate con otra persona', <Dibujo nombre="personas" />],
  ['/resumen', 'Resumen del mes y del año', 'Litros, gasto, bebida reina y mejor compañía', <Icono nombre="historial" />],
  ['/bebidas', 'Catálogo de bebidas', 'Añade las que falten', <Dibujo nombre="cerveza" />]
] as const;

export function Perfil({ alCambiar }: { alCambiar: (alias: string) => void }) {
  const { data: p } = useSuspenseQuery(consultas.perfil);
  const { data: inicio } = useQuery(consultas.inicio);
  const [dialogo, abrir] = useDialogo();
  const salir = useOutletContext<() => Promise<void>>();
  const { daily, weekend } = p.streaks;
  const conseguidos = p.achievements.filter(a => a.unlockedAt).length;
  return (
    <>
      <Titulo
        extra={
          <Boton onClick={() => abrir(<Ajustes datos={p.data} alCambiar={alCambiar} />)}>
            <Icono nombre="editar" />
            Ajustes
          </Boton>
        }
      >
        {p.data.alias}
      </Titulo>
      <Cifras
        datos={[
          ['Puntos', p.points],
          ['Consumiciones', p.drinks],
          ['Noches', p.nights]
        ]}
      />
      {inicio && <Aviso limite={inicio.limit} />}
      <h2>Rachas</h2>
      <div className="panel relleno">
        <Cifras
          datos={[
            ['Fines de semana seguidos', weekend.current],
            ['Tu mejor racha', weekend.best, 'findes'],
            ['Días seguidos', daily.current],
            ['Máximo de días', daily.best]
          ]}
        />
      </div>
      <ul className="panel lista">
        {ENLACES.map(([destino, titulo, detalle, icono]) => (
          <li key={destino}>
            <Link className="fila-enlace" to={destino}>
              <span>
                <strong>
                  {icono} {titulo}
                </strong>
                <span className="suave pequeno bloque-linea">{detalle}</span>
              </span>
              <Icono nombre="seguir" />
            </Link>
          </li>
        ))}
      </ul>
      <h2>
        Logros ({conseguidos} de {p.achievements.length})
      </h2>
      <ul className="logros">
        {p.achievements.map(a => (
          <li key={a.code} className={clases('panel', !a.unlockedAt && 'pendiente')}>
            <Icono nombre={a.unlockedAt ? 'trofeo' : 'candado'} titulo={a.unlockedAt ? 'Conseguido' : 'Por conseguir'} />
            <div>
              <strong>
                {a.name}
                {a.times > 1 && ` × ${a.times}`}
              </strong>
              <p className="suave pequeno">{a.description}</p>
              {a.unlockedAt && <p className="suave pequeno">{fechaHora(a.unlockedAt)}</p>}
            </div>
          </li>
        ))}
      </ul>
      <div className="solo-movil">
        <Boton onClick={salir}>
          <Icono nombre="salir" />
          Salir
        </Boton>
      </div>
      {dialogo}
    </>
  );
}

function Ajustes({ datos: d, alCambiar }: { datos: ProfileData; alCambiar: (alias: string) => void }) {
  const { data: grupos = [] } = useQuery(consultas.grupos);
  const guardar = async (datos: FormData) => {
    const alias = texto(datos, 'alias');
    await api('PUT', '/perfil', {
      alias,
      defaultGroupId: texto(datos, 'grupo') || null,
      unitsLimit: leerNumero(texto(datos, 'ube'), 'El aviso'),
      budget: leerNumero(texto(datos, 'presupuesto'), 'El presupuesto'),
      limitPeriod: texto(datos, 'periodo') as LimitPeriod
    } satisfies ProfileData);
    alCambiar(alias);
    avisar('Guardado.');
  };
  return (
    <Dialogo titulo="Ajustes" boton="Guardar" enviar={guardar}>
      <Campo texto="Tu alias, como te ven los demás">
        <input name="alias" required maxLength={40} defaultValue={d.alias} />
      </Campo>
      <Campo texto="Grupo que se abre al entrar">
        <Lista
          key={grupos.length}
          name="grupo"
          opciones={[['', 'Todos'], ...grupos.map(g => [g.id, g.name] as const)]}
          defaultValue={d.defaultGroupId ?? ''}
        />
      </Campo>
      <fieldset className="opciones">
        <legend>
          Aviso personal <span className="suave">(opcional)</span>
        </legend>
        <p className="suave pequeno">
          Solo lo ves tú y nunca te impide apuntar. Una UBE son 10 g de alcohol: una caña, media copa de vino o medio combinado. El
          Ministerio de Sanidad pone el{' '}
          <a
            href="https://www.sanidad.gob.es/areas/promocionPrevencion/alcohol/documentosTecnicos/home.htm"
            target="_blank"
            rel="noreferrer"
          >
            bajo riesgo
          </a>{' '}
          en 2 al día para hombres y 1 para mujeres.
        </p>
        <div className="campos">
          <Campo texto="UBE">
            <input name="ube" inputMode="decimal" autoComplete="off" defaultValue={escrito(d.unitsLimit)} />
          </Campo>
          <Campo texto="Presupuesto, en €">
            <input name="presupuesto" inputMode="decimal" autoComplete="off" defaultValue={escrito(d.budget)} />
          </Campo>
          <Campo texto="Cada">
            <Lista
              name="periodo"
              opciones={{ Night: 'Noche', Week: 'Semana' } satisfies Record<LimitPeriod, string>}
              defaultValue={d.limitPeriod ?? 'Night'}
            />
          </Campo>
        </div>
      </fieldset>
    </Dialogo>
  );
}
