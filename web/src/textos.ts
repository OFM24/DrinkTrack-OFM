// Nombres, números y fechas. Los nombres cubren cada valor del contrato: si la API añade uno, esto deja de compilar.
import { numero } from '@ofm24/ui';
import type { DrinkCategory, EventStatus, ReactionType, TimePeriod, VenueType } from './api.gen';

export const CATEGORIAS: Record<DrinkCategory, string> = {
  Beer: 'Cerveza',
  Wine: 'Vino y mezclas',
  Vermouth: 'Vermut',
  Cider: 'Sidra',
  Mixed: 'Copas',
  Shot: 'Chupitos',
  Liqueur: 'Licores'
};
/** El título de quien va primero en cada una. */
export const REYES: Record<DrinkCategory, string> = {
  Beer: 'Rey de la cerveza',
  Wine: 'Rey del vino',
  Vermouth: 'Rey del vermut',
  Cider: 'Rey de la sidra',
  Mixed: 'Rey de las copas',
  Shot: 'Rey de los chupitos',
  Liqueur: 'Rey de los licores'
};
export const PERIODOS: Record<TimePeriod, string> = {
  Tonight: 'Esta noche',
  Week: 'Semana',
  Month: 'Mes',
  Year: 'Año',
  AllTime: 'Siempre'
};
export const SITIOS: Record<VenueType, string> = {
  Bar: 'Bar',
  Pub: 'Pub',
  Pena: 'Peña',
  Home: 'Casa',
  Festival: 'Recinto o fiesta',
  Other: 'Otro'
};
export const ESTADOS: Record<EventStatus, string> = { Active: 'En marcha', Scheduled: 'Próximo', Closed: 'Cerrado' };
export const REACCIONES: Record<ReactionType, readonly [dibujo: string, nombre: string]> = {
  Cheers: ['🍻', 'Brindis'],
  Fire: ['🔥', 'Fuego'],
  Skull: ['💀', 'Me muero'],
  Clap: ['👏', 'Aplauso']
};

export const plural = (n: number, uno: string, varios = uno + 's') => `${numero(n)} ${n === 1 ? uno : varios}`;
export const puntos = (n: number) => plural(n, 'punto');
export const euros = (n: number) => n.toLocaleString('es', { style: 'currency', currency: 'EUR' });
export const hora = (cuando: string) => new Date(cuando).toLocaleTimeString('es', { timeStyle: 'short' });
export const fechaHora = (cuando: string) =>
  new Date(cuando).toLocaleString('es', { weekday: 'short', day: 'numeric', month: 'short', hour: '2-digit', minute: '2-digit' });
/** Una jornada, que llega sin hora: 2026-12-12 */
export const jornada = (fecha: string) =>
  new Date(fecha + 'T12:00:00').toLocaleDateString('es', { weekday: 'long', day: 'numeric', month: 'long' });

export function hace(cuando: string, ahora = Date.now()) {
  const minutos = Math.round((ahora - Date.parse(cuando)) / 60_000);
  if (minutos < 1) return 'ahora';
  if (minutos < 60) return `hace ${minutos} min`;
  if (minutos < 24 * 60) return `hace ${Math.round(minutos / 60)} h`;
  return new Date(cuando).toLocaleDateString('es', { day: 'numeric', month: 'short' });
}

/** Un campo de texto de un formulario, sin espacios alrededor. */
export const texto = (datos: FormData, nombre: string) => String(datos.get(nombre) ?? '').trim();

/** Admite coma o punto decimal. Vacío: null. */
export function leerNumero(escrito: string, nombre = 'El valor') {
  const limpio = escrito.trim().replace(',', '.');
  if (!limpio) return null;
  if (!/^\d+(\.\d+)?$/.test(limpio)) throw new Error(`${nombre} debe ser un número.`);
  return Number(limpio);
}
export function obligatorio<T>(valor: T | null, nombre: string): T {
  if (valor === null) throw new Error(`Falta ${nombre}.`);
  return valor;
}

/** Un número tal como se escribe en un campo. */
export const escrito = (valor: number | null | undefined) => (valor === null || valor === undefined ? '' : String(valor).replace('.', ','));
/** Fecha en hora local, como la pide un campo datetime-local. */
export const paraCampo = (f: Date) => new Date(f.getTime() - f.getTimezoneOffset() * 60000).toISOString().slice(0, 16);
export const deCampo = (valor: string) => new Date(valor).toISOString();
export const sinTildes = (t: string) => t.normalize('NFD').replace(/\p{M}/gu, '').toLowerCase();
export const contiene = (texto: string, buscado: string) => sinTildes(texto).includes(sinTildes(buscado.trim()));
