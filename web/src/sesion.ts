import { avisar } from '@ofm24/ui';
import { createContext, useContext } from 'react';
import type { SessionView } from './api.gen';

const ACCESO: Record<string, string> = {
  'sin-permiso': 'Tu usuario no tiene acceso a DrinkTrack. Pide a tu administrador del SSO que te lo asigne.',
  error: 'No se ha podido entrar con el SSO. Prueba otra vez.'
};

/**
 * El SSO devuelve al navegador a una dirección con el resultado. Se cuenta una vez y se limpia, para que recargar no lo repita.
 * Devuelve el mensaje que debe salir en el acceso.
 */
export function atenderVuelta(conSesion: boolean): string {
  const [, seccion, resultado = ''] = location.hash.split('/');
  const guardada = sessionStorage.getItem('volver');
  if (seccion === 'acceso') {
    sessionStorage.removeItem('volver');
    history.replaceState(null, '', location.pathname);
    const mensaje = ACCESO[resultado] ?? ACCESO.error!;
    if (!conSesion) return mensaje;
    avisar(mensaje, true);
  } else if (conSesion) {
    sessionStorage.removeItem('volver');
    if (guardada) history.replaceState(null, '', guardada);
  }
  return '';
}

export const SesionActual = createContext<SessionView | null>(null);
export const useYo = () => {
  const yo = useContext(SesionActual);
  if (!yo) throw new Error('No hay sesión.');
  return yo;
};
