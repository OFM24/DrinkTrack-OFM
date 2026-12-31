import { Boton, Campo, Dialogo, Etiqueta, Icono, Lista, Menu, avisar, numero, useDialogo } from '@ofm24/ui';
import { useSuspenseQuery } from '@tanstack/react-query';
import { useState } from 'react';
import type { DrinkCategory, DrinkData, DrinkView, FormatData, FormatView } from '../api.gen';
import { IconoBebida } from '../iconos';
import { api, consultas } from '../servidor';
import { useYo } from '../sesion';
import { CATEGORIAS, contiene, escrito, euros, leerNumero, obligatorio, puntos, texto } from '../textos';
import { Titulo } from './comunes';

export function Bebidas() {
  const yo = useYo();
  const { data: bebidas } = useSuspenseQuery(consultas.catalogo(yo.isAdmin));
  const [buscado, setBuscado] = useState('');
  const [dialogo, abrir] = useDialogo();
  const archivar = (ruta: string, archived: boolean) => async () => {
    await api('PUT', ruta, { archived });
    avisar(archived ? 'Archivada: lo ya apuntado se conserva.' : 'Recuperada.');
  };
  const deFormato = (b: DrinkView, f: FormatView) => [
    { texto: 'Editar', icono: 'editar' as const, alPulsar: () => abrir(<Formato bebida={b} formato={f} />) },
    {
      texto: f.archived ? 'Recuperar' : 'Archivar',
      icono: 'archivar' as const,
      alPulsar: archivar(`/bebidas/${b.id}/formatos/${f.id}/archivado`, !f.archived)
    }
  ];
  const deBebida = (b: DrinkView) => [
    { texto: 'Añadir un formato', icono: 'mas' as const, alPulsar: () => abrir(<Formato bebida={b} />) },
    yo.isAdmin && { texto: 'Cambiar nombre o tipo', icono: 'editar' as const, alPulsar: () => abrir(<Renombrar bebida={b} />) },
    yo.isAdmin && {
      texto: b.archived ? 'Recuperar' : 'Archivar',
      icono: 'archivar' as const,
      alPulsar: archivar(`/bebidas/${b.id}/archivada`, !b.archived)
    }
  ];
  return (
    <>
      <Titulo
        volver="/perfil"
        extra={
          <Boton variante="principal" onClick={() => abrir(<Nueva />)}>
            <Icono nombre="mas" />
            Añadir bebida
          </Boton>
        }
      >
        Bebidas
      </Titulo>
      <p className="suave">
        Los puntos salen del alcohol: unos dos por UBE.{yo.isAdmin ? ' Como administrador puedes cambiarlos; lo ya apuntado no varía.' : ''}
      </p>
      <input
        type="search"
        aria-label="Buscar bebida"
        placeholder="Buscar bebida"
        value={buscado}
        onChange={e => setBuscado(e.target.value)}
      />
      <ul className="panel lista">
        {bebidas
          .filter(b => contiene(b.name, buscado))
          .map(b => (
            <li key={b.id} className="bloque">
              <div className="fila">
                <IconoBebida categoria={b.category} />
                <strong className="crece corto">{b.name}</strong>
                {b.archived && <Etiqueta>Archivada</Etiqueta>}
                <Menu etiqueta={`Más acciones de ${b.name}`} opciones={deBebida(b)} />
              </div>
              <ul className="formatos-lista">
                {b.formats.map(f => (
                  <li key={f.id}>
                    <span className="crece">
                      {f.name}
                      {f.archived && ' (archivado)'}
                      <span className="suave pequeno bloque-linea">
                        {f.volumeMl} ml · {numero(f.alcoholPercentage)} % · {numero(f.standardUnits, 2)} UBE
                        {f.guidePrice !== null && ` · unos ${euros(f.guidePrice)}`}
                      </span>
                    </span>
                    <strong>{puntos(f.points)}</strong>
                    {yo.isAdmin && <Menu etiqueta={`Más acciones de ${b.name}, ${f.name}`} opciones={deFormato(b, f)} />}
                  </li>
                ))}
              </ul>
            </li>
          ))}
      </ul>
      {dialogo}
    </>
  );
}

const leerFormato = (d: FormData): FormatData => ({
  name: texto(d, 'formato'),
  volumeMl: obligatorio(leerNumero(texto(d, 'ml'), 'La cantidad'), 'la cantidad'),
  alcoholPercentage: obligatorio(leerNumero(texto(d, 'grados'), 'La graduación'), 'la graduación'),
  points: leerNumero(texto(d, 'puntos'), 'Los puntos'),
  guidePrice: leerNumero(texto(d, 'precio'), 'El precio')
});

const CamposFormato = ({ f, puntos: conPuntos }: { f?: FormatView | undefined; puntos: boolean }) => (
  <>
    <Campo texto="Formato">
      <input name="formato" required maxLength={40} autoComplete="off" placeholder="Tercio, copa, chupito…" defaultValue={f?.name} />
    </Campo>
    <div className="campos">
      <Campo texto="Cantidad, en ml">
        <input name="ml" required inputMode="numeric" pattern="[0-9]+" autoComplete="off" defaultValue={f?.volumeMl} />
      </Campo>
      <Campo texto="Graduación, en %">
        <input name="grados" required inputMode="decimal" autoComplete="off" defaultValue={escrito(f?.alcoholPercentage)} />
      </Campo>
      <Campo texto="Precio orientativo, en €">
        <input name="precio" inputMode="decimal" autoComplete="off" defaultValue={escrito(f?.guidePrice)} />
      </Campo>
      {conPuntos && (
        <Campo texto="Puntos (vacío: los del alcohol)">
          <input name="puntos" inputMode="numeric" pattern="[0-9]*" autoComplete="off" defaultValue={f?.points} />
        </Campo>
      )}
    </div>
  </>
);
const CamposBebida = ({ b }: { b?: DrinkView }) => (
  <>
    <Campo texto="Nombre">
      <input name="nombre" required maxLength={60} autoComplete="off" defaultValue={b?.name} />
    </Campo>
    <Campo texto="Tipo">
      <Lista name="tipo" opciones={CATEGORIAS} defaultValue={b?.category} />
    </Campo>
  </>
);
const leerBebida = (d: FormData) => ({ name: texto(d, 'nombre'), category: texto(d, 'tipo') as DrinkCategory });

const Nueva = () => (
  <Dialogo
    titulo="Añadir una bebida"
    boton="Añadir"
    enviar={d => api('POST', '/bebidas', { ...leerBebida(d), formats: [leerFormato(d)] } satisfies DrinkData)}
  >
    <CamposBebida />
    <CamposFormato puntos={useYo().isAdmin} />
  </Dialogo>
);
const Renombrar = ({ bebida: b }: { bebida: DrinkView }) => (
  <Dialogo titulo={`Cambiar ${b.name}`} boton="Guardar" enviar={d => api('PUT', `/bebidas/${b.id}`, leerBebida(d))}>
    <CamposBebida b={b} />
  </Dialogo>
);
const Formato = ({ bebida: b, formato: f }: { bebida: DrinkView; formato?: FormatView }) => (
  <Dialogo
    titulo={f ? `${b.name}, ${f.name.toLowerCase()}` : `Nuevo formato de ${b.name}`}
    boton="Guardar"
    enviar={d => api(f ? 'PUT' : 'POST', `/bebidas/${b.id}/formatos${f ? '/' + f.id : ''}`, leerFormato(d))}
  >
    <CamposFormato f={f} puntos={useYo().isAdmin} />
  </Dialogo>
);
