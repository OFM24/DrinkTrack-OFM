// Lo que se apunta se ve al momento, antes de que conteste el servidor. Si falla, se quita.
import type { InfiniteData, QueryClient } from '@tanstack/react-query';
import type { ConsumptionView, FeedView, HomeView, ReactionType, ReactionView, SessionView } from '../api.gen';
import { consultas } from '../servidor';

type Actividad = InfiniteData<FeedView, string>;

export interface Bebida {
  formatId: string;
  drinkName: string;
  formatName: string;
  category: ConsumptionView['category'];
  points: number;
}
export interface Lugar {
  id: string;
  name: string;
}

let siguiente = 0;
export const esProvisional = (c: ConsumptionView) => c.id.startsWith('provisional');

export function provisional(
  yo: SessionView,
  b: Bebida,
  cantidad: number,
  lugar: Lugar | null,
  evento: string | null,
  cuando?: string
): ConsumptionView {
  return {
    id: `provisional-${siguiente++}`,
    person: { id: yo.id, alias: yo.alias },
    isMine: true,
    formatId: b.formatId,
    drinkName: b.drinkName,
    formatName: b.formatName,
    category: b.category,
    quantity: cantidad,
    points: b.points * cantidad,
    standardUnits: 0,
    price: null,
    consumedAt: cuando ?? new Date().toISOString(),
    venueId: lugar?.id ?? null,
    venueName: lugar?.name ?? null,
    isVenuePrivate: false,
    eventName: evento,
    roundId: null,
    invitedBy: null,
    reactions: [],
    photoId: null
  };
}

const cambiarActividad = (cliente: QueryClient, cambio: (c: ConsumptionView[], primera: boolean) => ConsumptionView[]) =>
  cliente.setQueriesData<Actividad>(
    { queryKey: ['actividad'] },
    d => d && { ...d, pages: d.pages.map((p, i) => ({ ...p, consumptions: cambio(p.consumptions, i === 0) })) }
  );

/** Devuelve cómo dejarlo como estaba. */
export async function adelantar(cliente: QueryClient, nueva: ConsumptionView) {
  // Una respuesta que ya viene de camino borraría lo que se acaba de pintar.
  await Promise.all([cliente.cancelQueries({ queryKey: ['actividad'] }), cliente.cancelQueries({ queryKey: ['inicio'] })]);
  const sumar = (signo: 1 | -1) =>
    cliente.setQueryData<HomeView>(
      consultas.inicio.queryKey,
      h => h && { ...h, tonightPoints: h.tonightPoints + signo * nueva.points, tonightDrinks: h.tonightDrinks + signo * nueva.quantity }
    );
  cambiarActividad(cliente, (lista, primera) => (primera ? [nueva, ...lista] : lista));
  sumar(1);
  return () => {
    cambiarActividad(cliente, lista => lista.filter(c => c.id !== nueva.id));
    sumar(-1);
  };
}

export function reaccionar(
  actuales: readonly ReactionView[],
  tipo: ReactionType
): { reacciones: ReactionView[]; queda: ReactionType | null } {
  const mia = actuales.find(r => r.mine)?.type;
  const queda = mia === tipo ? null : tipo;
  const sinMia = actuales.map(r => (r.mine ? { ...r, count: r.count - 1, mine: false } : r)).filter(r => r.count > 0);
  if (queda === null) return { reacciones: sinMia, queda };
  return {
    queda,
    reacciones: sinMia.some(r => r.type === queda)
      ? sinMia.map(r => (r.type === queda ? { ...r, count: r.count + 1, mine: true } : r))
      : [...sinMia, { type: queda, count: 1, mine: true }]
  };
}

export async function ponerReacciones(cliente: QueryClient, id: string, reactions: ReactionView[]) {
  await cliente.cancelQueries({ queryKey: ['actividad'] });
  cambiarActividad(cliente, lista => lista.map(c => (c.id === id ? { ...c, reactions } : c)));
}
