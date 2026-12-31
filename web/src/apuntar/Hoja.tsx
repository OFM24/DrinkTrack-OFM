// Apuntar en dos pasos: qué bebida, y en qué formato. Todo lo demás viene puesto y se puede dejar como está.
import { Boton, Campo, Casilla, Contador, Dialogo, Icono, Lista, TextoError, clases, useCerrar } from '@ofm24/ui';
import { useQuery } from '@tanstack/react-query';
import { useEffect, useState, type KeyboardEvent } from 'react';
import { Link } from 'react-router';
import type { DrinkCategory, DrinkView, FormatView, QuickFormat } from '../api.gen';
import { IconoBebida } from '../iconos';
import { consultas } from '../servidor';
import { useYo } from '../sesion';
import { CATEGORIAS, contiene, deCampo, escrito, leerNumero, obligatorio, paraCampo, puntos, texto } from '../textos';
import { useApuntador, type Extras } from './Apuntador';
import { ElegirLocal } from './ElegirLocal';
import type { Bebida, Lugar } from './optimista';

type Modo = 'propia' | 'ronda';
const deFormato = (d: DrinkView, f: FormatView): Bebida => ({
  formatId: f.id,
  drinkName: d.name,
  formatName: f.name,
  category: d.category,
  points: f.points
});

export function Hoja({ modo }: { modo: Modo }) {
  const { data: bebidas, error } = useQuery(consultas.bebidas);
  const { data: inicio } = useQuery(consultas.inicio);
  const cerrar = useCerrar();
  const { apuntar } = useApuntador();
  const [elegida, setElegida] = useState<{ bebida: DrinkView; formato: string } | null>(null);
  const rapida = (q: QuickFormat) => {
    if (modo === 'propia') {
      cerrar();
      return void apuntar(q);
    }
    const bebida = bebidas?.find(b => b.formats.some(f => f.id === q.formatId));
    if (bebida) setElegida({ bebida, formato: q.formatId });
  };
  if (elegida)
    return (
      <Formato
        modo={modo}
        {...elegida}
        sugerido={inicio?.venue ?? null}
        evento={inicio?.event?.name ?? null}
        volver={() => setElegida(null)}
      />
    );
  return (
    <Dialogo titulo={modo === 'ronda' ? 'Invitar a una ronda' : '¿Qué te has pedido?'} cerrarTexto="Cerrar">
      {error && <TextoError>{error.message}</TextoError>}
      {inicio && inicio.quick.length > 0 && <Rapidas opciones={inicio.quick.slice(0, 4)} alPulsar={rapida} />}
      {bebidas ? (
        <Buscador bebidas={bebidas} alElegir={bebida => setElegida({ bebida, formato: bebida.formats[0]!.id })} />
      ) : (
        !error && (
          <p className="suave" role="status">
            Cargando…
          </p>
        )
      )}
    </Dialogo>
  );
}

export const Rapidas = ({ opciones, alPulsar }: { opciones: readonly QuickFormat[]; alPulsar: (q: QuickFormat) => unknown }) => (
  <div className="rapidas">
    {opciones.map(q => (
      <Boton
        key={q.formatId}
        className="rapida"
        onClick={() => {
          void alPulsar(q);
        }}
      >
        <IconoBebida categoria={q.category} />
        <span>
          <strong>{q.drinkName}</strong>
          <span className="suave">{q.formatName}</span>
        </span>
        <span className="mas">+{q.points}</span>
      </Boton>
    ))}
  </div>
);

function Buscador({ bebidas, alElegir }: { bebidas: readonly DrinkView[]; alElegir: (b: DrinkView) => void }) {
  const [buscado, setBuscado] = useState('');
  const [categoria, setCategoria] = useState<DrinkCategory | null>(null);
  const cerrar = useCerrar();
  const visibles = bebidas.filter(b => (!categoria || b.category === categoria) && contiene(b.name, buscado));
  const alPulsarTecla = (e: KeyboardEvent) => {
    if (e.key !== 'Enter') return;
    e.preventDefault();
    if (visibles.length === 1) alElegir(visibles[0]!);
  };
  return (
    <>
      <input
        type="search"
        aria-label="Buscar bebida"
        placeholder="Buscar bebida"
        value={buscado}
        autoComplete="off"
        onChange={e => setBuscado(e.target.value)}
        onKeyDown={alPulsarTecla}
      />
      <div className="chips deslizable">
        {(Object.keys(CATEGORIAS) as DrinkCategory[]).map(c => (
          <Boton
            key={c}
            className={clases('chip', categoria === c && 'elegido')}
            aria-pressed={categoria === c}
            onClick={() => setCategoria(categoria === c ? null : c)}
          >
            {CATEGORIAS[c]}
          </Boton>
        ))}
      </div>
      <ul className="catalogo">
        {visibles.map(b => (
          <li key={b.id}>
            <Boton onClick={() => alElegir(b)}>
              <IconoBebida categoria={b.category} />
              <span className="crece">{b.name}</span>
              <Icono nombre="seguir" />
            </Boton>
          </li>
        ))}
      </ul>
      {visibles.length === 0 && (
        <p className="suave">
          No está en el catálogo.{' '}
          <Link to="/bebidas" onClick={cerrar}>
            Añádela
          </Link>{' '}
          y aparecerá aquí.
        </p>
      )}
    </>
  );
}

function Formato({
  modo,
  bebida,
  formato,
  sugerido,
  evento,
  volver
}: {
  modo: Modo;
  bebida: DrinkView;
  formato: string;
  sugerido: Lugar | null;
  evento: string | null;
  volver: () => void;
}) {
  const { apuntar, invitar } = useApuntador();
  const yo = useYo();
  const [elegido, setElegido] = useState(formato);
  const [lugar, setLugar] = useState(sugerido);
  const [gente, setGente] = useState<Invitados | null>(null);
  const f = bebida.formats.find(x => x.id === elegido)!;
  const guardar = async (datos: FormData) => {
    if (modo === 'ronda') {
      const personas = gente?.personas ?? [];
      if (!personas.some(p => p !== yo.id)) throw new Error('Elige al menos a otra persona.');
      return invitar(deFormato(bebida, f), {
        people: personas,
        groupId: gente!.grupo,
        venueId: lugar?.id ?? null,
        totalCost: leerNumero(texto(datos, 'precio'), 'El coste')
      });
    }
    const cuando = texto(datos, 'cuando');
    const extras: Extras = {
      cantidad: obligatorio(leerNumero(texto(datos, 'cantidad'), 'La cantidad'), 'la cantidad'),
      lugar,
      precio: leerNumero(texto(datos, 'precio'), 'El precio'),
      cuando: cuando ? deCampo(cuando) : undefined,
      sinEvento: datos.has('sinEvento')
    };
    // Sin esperar: la hoja se cierra y la bebida ya está en la lista.
    void apuntar(deFormato(bebida, f), extras);
  };
  return (
    <Dialogo
      titulo={
        <>
          <Boton variante="solo" aria-label="Volver a las bebidas" onClick={volver}>
            <Icono nombre="volver" />
          </Boton>
          {bebida.name}
        </>
      }
      boton={modo === 'ronda' ? 'Apuntar ronda' : `Guardar +${f.points}`}
      enviar={guardar}
    >
      <fieldset className="opciones">
        <legend>Formato</legend>
        <div className="formatos">
          {bebida.formats.map(x => (
            <Boton
              key={x.id}
              className={clases('formato', x.id === elegido && 'elegido')}
              aria-pressed={x.id === elegido}
              onClick={() => setElegido(x.id)}
            >
              <strong>{x.name}</strong>
              <span>
                {x.volumeMl} ml · {puntos(x.points)}
              </span>
            </Boton>
          ))}
        </div>
      </fieldset>
      {modo === 'ronda' && <ElegirGente alCambiar={setGente} />}
      <ElegirLocal valor={lugar} alElegir={setLugar} />
      {modo === 'ronda' ? (
        <Campo texto="Coste de la ronda, en € (opcional)">
          <input name="precio" inputMode="decimal" autoComplete="off" />
        </Campo>
      ) : (
        <details>
          <summary>Cantidad, precio y hora</summary>
          <div className="bloque">
            <Campo texto="Cantidad">
              <Contador nombre="Cantidad" name="cantidad" paso={1} minimo={1} defaultValue="1" inputMode="numeric" />
            </Campo>
            <div className="campos anchos">
              <Campo texto="Precio por unidad, en €">
                <input name="precio" inputMode="decimal" autoComplete="off" placeholder={escrito(f.guidePrice)} />
              </Campo>
              <Campo texto="Cuándo, si no es ahora">
                <input type="datetime-local" name="cuando" max={paraCampo(new Date())} />
              </Campo>
            </div>
            {evento && <Casilla name="sinEvento" texto={`Que no cuente para «${evento}»`} />}
          </div>
        </details>
      )}
    </Dialogo>
  );
}

interface Invitados {
  grupo: string;
  personas: string[];
}

const guardados = (id: string): string[] => {
  try {
    return JSON.parse(localStorage.getItem('ronda-' + id) ?? '[]') as string[];
  } catch {
    return [];
  }
};

/** Recuerda a quién se invitó la última vez en cada grupo: suele ser la misma mesa. */
function ElegirGente({ alCambiar }: { alCambiar: (g: Invitados) => void }) {
  const { data: grupos } = useQuery(consultas.grupos);
  const { data: inicio } = useQuery(consultas.inicio);
  const yo = useYo();
  const cerrar = useCerrar();
  const [grupo, setGrupo] = useState<string | null>(null);
  const [marcados, setMarcados] = useState<string[] | null>(null);
  const actual = grupos?.find(g => g.id === (grupo ?? inicio?.defaultGroupId)) ?? grupos?.[0];
  const { data: balance } = useQuery({ ...consultas.balance({ grupo: actual?.id }), enabled: !!actual });
  const miembros = actual?.members ?? [];
  const previos = actual ? guardados(actual.id).filter(p => miembros.some(m => m.person.id === p)) : [];
  const elegidos = marcados ?? (previos.length ? previos : [yo.id]);
  const poner = (id: string, personas: string[]) => {
    localStorage.setItem('ronda-' + id, JSON.stringify(personas));
    setMarcados(personas);
    alCambiar({ grupo: id, personas });
  };
  useEffect(() => {
    if (actual && marcados === null) poner(actual.id, elegidos);
  }); // Quien guarda debe conocer también lo que venía marcado.
  if (!grupos)
    return (
      <p className="suave" role="status">
        Cargando…
      </p>
    );
  if (!actual)
    return (
      <p>
        Para invitar hace falta un grupo.{' '}
        <Link to="/grupos" onClick={cerrar}>
          Crea uno o entra con un código
        </Link>
        .
      </p>
    );

  return (
    <fieldset className="opciones">
      <legend>Para quién ({elegidos.length})</legend>
      {balance?.nextToPay && (
        <p className="suave pequeno">
          Según lo apuntado, le toca pagar a {balance.nextToPay.id === yo.id ? 'ti' : balance.nextToPay.alias}.
        </p>
      )}
      {grupos.length > 1 && (
        <Lista
          aria-label="Grupo"
          opciones={grupos.map(g => [g.id, g.name] as const)}
          value={actual.id}
          onChange={e => {
            setGrupo(e.target.value);
            setMarcados(null);
          }}
        />
      )}
      <div className="chips">
        {miembros.map(({ person: p, isMe }) => {
          const puesto = elegidos.includes(p.id);
          const alternar = () => poner(actual.id, puesto ? elegidos.filter(x => x !== p.id) : [...elegidos, p.id]);
          return (
            <Boton key={p.id} className={clases('chip', puesto && 'elegido')} aria-pressed={puesto} onClick={alternar}>
              {isMe ? 'Yo' : p.alias}
            </Boton>
          );
        })}
        {elegidos.length < miembros.length && (
          <Boton
            className="chip"
            onClick={() =>
              poner(
                actual.id,
                miembros.map(m => m.person.id)
              )
            }
          >
            Todos
          </Boton>
        )}
      </div>
    </fieldset>
  );
}
