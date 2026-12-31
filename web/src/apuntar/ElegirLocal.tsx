import { Boton, Campo, Casilla, Lista, clases } from '@ofm24/ui';
import { useQuery } from '@tanstack/react-query';
import { useState } from 'react';
import type { VenueData, VenueType, VenueView } from '../api.gen';
import { Dibujo } from '../iconos';
import { api, consultas } from '../servidor';
import { SITIOS, contiene, sinTildes } from '../textos';
import type { Lugar } from './optimista';

const posicion = () =>
  new Promise<GeolocationPosition>((bien, mal) =>
    navigator.geolocation.getCurrentPosition(
      bien,
      () => mal(new Error('No se ha podido leer tu ubicación. Quita la casilla para crearlo sin ella.')),
      { timeout: 8000 }
    )
  );

/** Los últimos sitios a un toque. Escribiendo se busca y, si no está, se crea. */
export function ElegirLocal({ valor, alElegir }: { valor: Lugar | null; alElegir: (lugar: Lugar | null) => void }) {
  const { data: locales = [] } = useQuery(consultas.locales);
  const [buscado, setBuscado] = useState('');
  const [buscando, setBuscando] = useState(false);
  const abiertos = locales.filter(l => !l.archived);
  const recientes = abiertos.filter(l => l.lastVisit).slice(0, 4);
  const chips: Lugar[] = valor && !recientes.some(r => r.id === valor.id) ? [valor, ...recientes.slice(0, 3)] : recientes;
  const encontrados = buscado.trim() ? abiertos.filter(l => contiene(`${l.name} ${l.locality ?? ''}`, buscado)).slice(0, 6) : [];
  const elegir = (l: Lugar | null) => {
    alElegir(l);
    setBuscando(false);
    setBuscado('');
  };

  return (
    <fieldset className="opciones">
      <legend>
        Dónde <span className="suave">(opcional)</span>
      </legend>
      <div className="chips">
        {chips.map(l => (
          <Boton
            key={l.id}
            className={clases('chip', valor?.id === l.id && 'elegido')}
            aria-pressed={valor?.id === l.id}
            onClick={() => elegir(l)}
          >
            <Dibujo nombre="sitio" />
            {l.name}
          </Boton>
        ))}
        <Boton className={clases('chip', !valor && 'elegido')} aria-pressed={!valor} onClick={() => elegir(null)}>
          Sin local
        </Boton>
        {!buscando && (
          <Boton className="chip" onClick={() => setBuscando(true)}>
            Otro…
          </Boton>
        )}
      </div>
      {buscando && (
        <>
          <input
            autoFocus
            aria-label="Buscar o crear un local"
            placeholder="Nombre del local"
            value={buscado}
            maxLength={80}
            autoComplete="off"
            onChange={e => setBuscado(e.target.value)}
            onKeyDown={e => {
              if (e.key === 'Enter') e.preventDefault();
            }}
          />
          {encontrados.length > 0 && (
            <div className="chips">
              {encontrados.map(l => (
                <Boton key={l.id} className="chip" onClick={() => elegir(l)}>
                  {l.name}
                  {l.locality && <span className="suave">{l.locality}</span>}
                </Boton>
              ))}
            </div>
          )}
          {buscado.trim() && !encontrados.some(l => sinTildes(l.name) === sinTildes(buscado.trim())) && (
            <Nuevo nombre={buscado.trim()} alCrear={elegir} />
          )}
        </>
      )}
    </fieldset>
  );
}

function Nuevo({ nombre, alCrear }: { nombre: string; alCrear: (l: Lugar) => void }) {
  const [tipo, setTipo] = useState<VenueType>('Bar');
  const [localidad, setLocalidad] = useState(localStorage.getItem('localidad') ?? '');
  const [ubicar, setUbicar] = useState(false);
  const crear = async () => {
    const donde = ubicar && tipo !== 'Home' ? (await posicion()).coords : null;
    const nuevo = await api<VenueView>('POST', '/locales', {
      name: nombre,
      type: tipo,
      locality: localidad.trim() || null,
      latitude: donde?.latitude ?? null,
      longitude: donde?.longitude ?? null
    } satisfies VenueData);
    localStorage.setItem('localidad', localidad.trim());
    alCrear(nuevo);
  };
  return (
    <div className="panel relleno bloque">
      <Boton variante="principal" onClick={crear}>
        Crear «{nombre}»
      </Boton>
      <div className="campos">
        <Campo texto="Tipo">
          <Lista opciones={SITIOS} value={tipo} onChange={e => setTipo(e.target.value as VenueType)} />
        </Campo>
        <Campo texto="Localidad (opcional)">
          <input value={localidad} maxLength={60} onChange={e => setLocalidad(e.target.value)} />
        </Campo>
      </div>
      {tipo === 'Home' ? (
        <p className="suave pequeno">Los demás verán «Una casa»: ni el nombre ni la ubicación.</p>
      ) : (
        'geolocation' in navigator && <Casilla texto="Guardar dónde está" checked={ubicar} onChange={e => setUbicar(e.target.checked)} />
      )}
    </div>
  );
}
