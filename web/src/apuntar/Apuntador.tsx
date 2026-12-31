import { Boton, Icono, avisar, mensajeDe, useDialogo, ErrorApi } from '@ofm24/ui';
import { useQueryClient } from '@tanstack/react-query';
import { createContext, useContext, useEffect, useMemo, useRef, useState, type ReactNode } from 'react';
import type {
  AchievementView,
  ConsumptionData,
  ConsumptionView,
  HomeView,
  LimitView,
  RecordResult,
  RoundData,
  RoundResult
} from '../api.gen';
import { Confirmar } from '../dialogos';
import { api, consultas } from '../servidor';
import { useYo } from '../sesion';
import { puntos } from '../textos';
import { Corregir } from './Corregir';
import { Hoja } from './Hoja';
import { adelantar, provisional, type Bebida, type Lugar } from './optimista';

export interface Extras {
  cantidad?: number;
  lugar?: Lugar | null;
  precio?: number | null;
  cuando?: string | undefined;
  sinEvento?: boolean;
}

interface Apuntador {
  /** Guarda ya, con el último local y el evento en marcha. */
  apuntar: (bebida: Bebida, extras?: Extras) => Promise<void>;
  yoTambien: (de: ConsumptionView) => Promise<void>;
  invitar: (bebida: Bebida, datos: Omit<RoundData, 'formatId' | 'confirmed'>) => Promise<void>;
  abrirHoja: (modo: 'propia' | 'ronda') => void;
  corregir: (c: ConsumptionView) => void;
}
const Contexto = createContext<Apuntador | null>(null);
export const useApuntador = () => useContext(Contexto)!;

interface Hecho {
  texto: string;
  detalle?: string | undefined;
  deshacer: () => Promise<unknown>;
  corregir?: ConsumptionView;
}
const DURA = 9000;
const AVISOS: Partial<Record<NonNullable<LimitView['level']>, string>> = {
  Over: 'Has pasado el aviso que te pusiste.',
  Near: 'Estás cerca del aviso que te pusiste.'
};

export function Apuntador({ children }: { children: ReactNode }) {
  const cliente = useQueryClient();
  const yo = useYo();
  const [dialogo, abrir] = useDialogo();
  const [hecho, setHecho] = useState<Hecho | null>(null);
  const enviando = useRef(new Set<string>());
  useEffect(() => {
    if (!hecho) return;
    const reloj = setTimeout(() => setHecho(null), DURA);
    return () => clearTimeout(reloj);
  }, [hecho]);

  const acciones = useMemo<Apuntador>(() => {
    const logros = (lista: readonly AchievementView[]) => (lista.length ? `Logro: ${lista.map(l => l.name).join(', ')}` : undefined);
    const contar = ({ consumption: c, unlocked, limit }: RecordResult) =>
      setHecho({
        texto: `${c.quantity > 1 ? c.quantity + ' × ' : ''}${c.drinkName}${c.venueName ? ` en ${c.venueName}` : ''}: +${puntos(c.points)}`,
        detalle: [limit.level && AVISOS[limit.level], logros(unlocked)].filter(Boolean).join(' ') || undefined,
        deshacer: () => api('DELETE', `/consumiciones/${c.id}`),
        corregir: c
      });

    /** Pinta, envía y, si el servidor cree que es un doble toque, pregunta. */
    async function enviar(vista: ConsumptionView, pedir: (confirmed: boolean) => Promise<RecordResult>, confirmado = false) {
      if (!confirmado && enviando.current.has(vista.formatId)) return; // El segundo toque llega antes que la respuesta del primero.
      enviando.current.add(vista.formatId);
      const quitar = await adelantar(cliente, vista);
      navigator.vibrate?.(15);
      try {
        contar(await pedir(confirmado));
      } catch (error) {
        quitar();
        if (!(error instanceof ErrorApi) || error.estado !== 409) return avisar(mensajeDe(error), true);
        abrir(
          <Confirmar
            titulo="¿Otra más?"
            texto={error.message}
            boton="Apuntar otra"
            peligro={false}
            enviar={() => {
              void enviar(vista, pedir, true);
            }}
          />
        );
      } finally {
        enviando.current.delete(vista.formatId);
      }
    }

    const inicio = () => cliente.getQueryData<HomeView>(consultas.inicio.queryKey);
    async function invitar(bebida: Bebida, datos: Omit<RoundData, 'formatId' | 'confirmed'>, confirmed = false): Promise<void> {
      try {
        const r = await api<RoundResult>('POST', '/rondas', { ...datos, formatId: bebida.formatId, confirmed } satisfies RoundData);
        setHecho({
          texto: `Ronda para ${r.consumptions.length} apuntada`,
          detalle: logros(r.unlocked),
          deshacer: () => api('DELETE', `/rondas/${r.id}`)
        });
      } catch (error) {
        if (!(error instanceof ErrorApi) || error.estado !== 409) throw error; // La hoja sigue abierta con el motivo.
        abrir(
          <Confirmar
            titulo="¿Otra ronda?"
            texto={error.message}
            boton="Apuntar otra"
            peligro={false}
            enviar={() => invitar(bebida, datos, true)}
          />
        );
      }
    }

    return {
      apuntar: (b, { cantidad = 1, lugar, precio = null, cuando, sinEvento = false } = {}) => {
        const sitio = lugar === undefined ? (inicio()?.venue ?? null) : lugar;
        const evento = sinEvento || cuando ? null : (inicio()?.event?.name ?? null);
        const datos = {
          formatId: b.formatId,
          quantity: cantidad,
          at: cuando ?? null,
          venueId: sitio?.id ?? null,
          price: precio,
          withoutEvent: sinEvento
        };
        return enviar(provisional(yo, b, cantidad, sitio, evento, cuando), confirmed =>
          api('POST', '/consumiciones', { ...datos, confirmed } satisfies ConsumptionData)
        );
      },
      yoTambien: de => {
        const una = { ...de, points: de.points / de.quantity };
        const sitio = de.venueId ? { id: de.venueId, name: de.venueName ?? '' } : null;
        return enviar(provisional(yo, una, 1, sitio, inicio()?.event?.name ?? null), confirmed =>
          api('POST', `/consumiciones/${de.id}/yo-tambien`, { confirmed })
        );
      },
      invitar: (b, datos) => invitar(b, datos),
      abrirHoja: modo => abrir(<Hoja modo={modo} />),
      corregir: c => abrir(<Corregir consumicion={c} />)
    };
  }, [cliente, yo, abrir]);

  return (
    <Contexto value={acciones}>
      {children}
      {dialogo}
      <div className="hecho-zona" role="status" aria-live="polite">
        {hecho && (
          <div className="hecho">
            <Icono nombre="hecho" />
            <p className="crece">
              <strong>{hecho.texto}</strong>
              {hecho.detalle && <span>{hecho.detalle}</span>}
            </p>
            {hecho.corregir && (
              <Boton
                onClick={() => {
                  acciones.corregir(hecho.corregir!);
                  setHecho(null);
                }}
              >
                Detalles
              </Boton>
            )}
            <Boton
              onClick={async () => {
                await hecho.deshacer();
                setHecho(null);
              }}
            >
              Deshacer
            </Boton>
          </div>
        )}
      </div>
    </Contexto>
  );
}
