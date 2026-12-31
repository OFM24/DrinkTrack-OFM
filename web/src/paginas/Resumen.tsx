import { Boton, Cifras, Columnas, Icono, Vacio, avisar, numero } from '@ofm24/ui';
import { useQuery } from '@tanstack/react-query';
import { useState } from 'react';
import { consultas } from '../servidor';
import { euros, plural, puntos } from '../textos';
import { Opciones, Titulo } from './comunes';

const MESES = Array.from({ length: 12 }, (_, i) => new Date(2026, i, 1).toLocaleDateString('es', { month: 'long' }));

export function Resumen() {
  const hoy = new Date();
  const [modo, setModo] = useState<'mes' | 'anio'>('mes');
  const [atras, setAtras] = useState(0);
  const dia = modo === 'mes' ? new Date(hoy.getFullYear(), hoy.getMonth() - atras, 1) : new Date(hoy.getFullYear() - atras, 0, 1);
  const anio = dia.getFullYear();
  const mes = modo === 'mes' ? dia.getMonth() + 1 : null;
  const nombre = mes ? `${MESES[mes - 1]} de ${anio}` : String(anio);
  const { data: r } = useQuery(consultas.resumen(anio, mes));
  const compartir = async () => {
    const text = `Mi ${nombre} en DrinkTrack: ${puntos(r!.points)}, ${numero(r!.liters)} litros${r!.topDrink ? ` y mucha ${r!.topDrink.toLowerCase()}` : ''}.`;
    if (navigator.share) return navigator.share({ text }).catch(() => {});
    await navigator.clipboard.writeText(text);
    avisar('Copiado.');
  };
  return (
    <>
      <Titulo volver="/perfil">Resumen</Titulo>
      <Opciones
        nombre="Periodo"
        opciones={{ mes: 'Mes', anio: 'Año' }}
        valor={modo}
        alCambiar={m => {
          setModo(m);
          setAtras(0);
        }}
      />
      <div className="fila">
        <Boton variante="solo" aria-label="Anterior" onClick={() => setAtras(atras + 1)}>
          <Icono nombre="volver" />
        </Boton>
        <strong className="mayuscula">{nombre}</strong>
        <Boton variante="solo" aria-label="Siguiente" disabled={atras === 0} onClick={() => setAtras(atras - 1)}>
          <Icono nombre="seguir" />
        </Boton>
      </div>
      {!r && (
        <p className="suave" role="status">
          Cargando…
        </p>
      )}
      {r?.drinks === 0 && (
        <Vacio>
          <p>No apuntaste nada en {nombre}.</p>
        </Vacio>
      )}
      {r && r.drinks !== 0 && (
        <>
          <section className="panel tarjeta bloque">
            <p className="grande">{puntos(r.points)}</p>
            <Cifras
              datos={[
                ['Litros', numero(r.liters)],
                ['UBE', numero(r.standardUnits)],
                ['Noches', r.nights],
                r.spent > 0 && ['Gastado', euros(r.spent)]
              ]}
            />
            <ul>
              {r.topDrink && (
                <li>
                  Tu bebida: <strong>{r.topDrink}</strong>, {plural(r.topDrinkCount, 'vez', 'veces')}.
                </li>
              )}
              {r.topVenue && (
                <li>
                  Tu sitio: <strong>{r.topVenue}</strong>.
                </li>
              )}
              {r.bestCompanion && (
                <li>
                  Tu mejor compañía: <strong>{r.bestCompanion.alias}</strong>, {plural(r.companionNights, 'noche')}.
                </li>
              )}
              {r.achievements.length > 0 && (
                <li>
                  Logros: <strong>{r.achievements.join(', ')}</strong>.
                </li>
              )}
            </ul>
            <div>
              <Boton onClick={compartir}>
                <Icono nombre="fuera" />
                Compartir
              </Boton>
            </div>
          </section>
          {!mes && (
            <div className="panel relleno">
              <Columnas
                titulo="Consumiciones por mes"
                datos={r.drinksByMonth.map((valor, i) => ({ etiqueta: MESES[i]!.slice(0, 3), valor }))}
                unidad=""
              />
            </div>
          )}
        </>
      )}
    </>
  );
}
