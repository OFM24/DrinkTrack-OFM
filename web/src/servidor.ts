import { ErrorApi, crearApi, type Metodo } from '@ofm24/ui';
import { QueryClient, infiniteQueryOptions, queryOptions } from '@tanstack/react-query';
import type {
  BalanceView,
  DrinkCategory,
  DrinkView,
  EventView,
  FeedView,
  GroupView,
  HeadToHeadView,
  HomeView,
  NightView,
  PersonView,
  ProfileView,
  RankingRow,
  RouteView,
  TimePeriod,
  VenueDetail,
  VenueView,
  WrappedView
} from './api.gen';

let conSesion = false;
export const sesionAbierta = (abierta: boolean) => {
  conSesion = abierta;
};

const SIN_CONEXION = 'No hay conexión con el servidor. No se ha guardado.';
const CABECERAS = { 'X-Requested-With': 'panel' };

/** La sesión dura poco a propósito. Si caduca a mitad, el SSO suele renovarla sin preguntar y se vuelve a la misma página. */
function alCaducar() {
  if (!conSesion) return;
  conSesion = false;
  sessionStorage.setItem('volver', location.hash);
  location.href = '/api/sso/entrar';
}

const pedir = crearApi({
  cabeceras: () => CABECERAS,
  sinConexion: SIN_CONEXION,
  mensajes: { 400: 'Revisa los datos: falta alguno o no es válido.' },
  alCaducar
});

let renovar = () => {};

/** Tras escribir se renueva lo que está en pantalla y se olvida lo demás: una bebida cambia el ranking, los locales, los logros… */
export async function api<T = void>(metodo: Metodo, ruta: string, cuerpo?: unknown, señal?: AbortSignal) {
  const respuesta = await pedir<T>(metodo, ruta, cuerpo, señal);
  if (metodo !== 'GET') renovar();
  return respuesta;
}

/** El archivo va tal cual en el cuerpo, sin pasar por JSON. */
export async function enviarFoto(consumicion: string, foto: File) {
  const respuesta = await fetch(`/api/consumiciones/${consumicion}/foto`, {
    method: 'PUT',
    headers: { ...CABECERAS, 'Content-Type': 'application/octet-stream' },
    body: foto
  }).catch(() => {
    throw new ErrorApi(0, SIN_CONEXION);
  });
  if (!respuesta.ok) {
    if (respuesta.status === 401) alCaducar();
    const problema = (await respuesta.json().catch(() => null)) as { detail?: string } | null;
    throw new ErrorApi(respuesta.status, problema?.detail ?? 'No se ha podido guardar la foto.');
  }
  renovar();
}

export function crearCliente() {
  const cliente = new QueryClient({ defaultOptions: { queries: { networkMode: 'always', retry: false, staleTime: 5000 } } });
  renovar = () => {
    cliente.removeQueries({ type: 'inactive', predicate: q => !FIJAS.has(String(q.queryKey[0])) });
    void cliente.invalidateQueries();
  };
  return cliente;
}
/** Se necesitan al instante al apuntar: se renuevan, pero no se olvidan. */
const FIJAS = new Set(['inicio', 'bebidas', 'locales', 'grupos']);

const parametros = (valores: Record<string, string | number | null | undefined>) => {
  const p = new URLSearchParams(
    Object.entries(valores)
      .filter(([, v]) => v !== null && v !== undefined && v !== '')
      .map(([k, v]) => [k, String(v)])
  );
  return p.size ? '?' + p : '';
};
const leer = <T>(...ruta: [string, ...string[]]) =>
  queryOptions({ queryKey: ruta, queryFn: ({ signal }) => api<T>('GET', '/' + ruta.join('/'), undefined, signal) });

/** De quién se mira: todos, un grupo o un evento. */
export interface Ambito {
  grupo?: string | undefined;
  evento?: string | undefined;
}

export const consultas = {
  inicio: leer<HomeView>('inicio'),
  bebidas: leer<DrinkView[]>('bebidas'),
  /** Para gestionarlo: a un administrador también le salen las archivadas. */
  catalogo: (archivadas: boolean) =>
    queryOptions({
      queryKey: ['bebidas', archivadas],
      queryFn: () => api<DrinkView[]>('GET', '/bebidas' + parametros({ archivadas: archivadas ? 'true' : null }))
    }),
  locales: leer<VenueView[]>('locales'),
  local: (id: string) => leer<VenueDetail>('locales', id),
  grupos: leer<GroupView[]>('grupos'),
  grupo: (id: string) => leer<GroupView>('grupos', id),
  eventos: leer<EventView[]>('eventos'),
  evento: (id: string) => leer<EventView>('eventos', id),
  personas: leer<PersonView[]>('personas'),
  perfil: leer<ProfileView>('perfil'),
  noches: leer<NightView[]>('noches'),
  noche: (fecha: string) => leer<RouteView>('noches', fecha),
  caraACara: (id: string) => leer<HeadToHeadView>('cara-a-cara', id),
  resumen: (anio: number, mes: number | null) =>
    queryOptions({ queryKey: ['resumen', anio, mes], queryFn: () => api<WrappedView>('GET', '/resumen' + parametros({ anio, mes })) }),
  balance: (a: Ambito) =>
    queryOptions({ queryKey: ['balance', a], queryFn: () => api<BalanceView>('GET', '/rondas/balance' + parametros({ ...a })) }),
  ranking: (a: Ambito, periodo: TimePeriod, categoria: DrinkCategory | '') =>
    queryOptions({
      queryKey: ['ranking', a, periodo, categoria],
      queryFn: () => api<RankingRow[]>('GET', '/ranking' + parametros({ ...a, periodo, categoria }))
    }),
  actividad: (a: Ambito) =>
    infiniteQueryOptions({
      queryKey: ['actividad', a],
      initialPageParam: '',
      refetchInterval: 20_000,
      queryFn: ({ pageParam }) => api<FeedView>('GET', '/actividad' + parametros({ ...a, antes: pageParam })),
      getNextPageParam: (ultima: FeedView) => ultima.before ?? undefined
    })
};
