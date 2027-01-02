import { act, render, screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { beforeEach, expect, test, vi } from 'vitest';
import { App } from '../src/App';
import type { ConsumptionView, DrinkView, FeedView, GroupView, HomeView, RecordResult, VenueView } from '../src/api.gen';
import { crearCliente, sesionAbierta } from '../src/servidor';
import { atenderVuelta } from '../src/sesion';

const ANA = { id: 'ana', alias: 'Ana' };
const LUIS = { id: 'luis', alias: 'Luis' };
const limit = { units: 0, spent: 0, unitsLimit: null, budget: null, period: 'Night' as const, level: null };
const consumicion = (id: string, mas: Partial<ConsumptionView> = {}): ConsumptionView => ({
  id,
  person: LUIS,
  isMine: false,
  formatId: 'tercio',
  drinkName: 'Cerveza',
  formatName: 'Tercio',
  category: 'Beer',
  quantity: 1,
  points: 3,
  standardUnits: 1.3,
  price: null,
  consumedAt: new Date(Date.now() - 180_000).toISOString(),
  venueId: 'pepe',
  venueName: 'Bar Pepe',
  isVenuePrivate: false,
  eventName: null,
  roundId: null,
  invitedBy: null,
  reactions: [],
  photoId: null,
  ...mas
});
const formato = (id: string, name: string, points: number) => ({
  id,
  name,
  volumeMl: 330,
  alcoholPercentage: 5,
  standardUnits: 1.3,
  points,
  guidePrice: 2.8,
  archived: false
});
const bebidas: DrinkView[] = [
  {
    id: 'cerveza',
    name: 'Cerveza',
    category: 'Beer',
    archived: false,
    formats: [formato('cana', 'Caña', 2), formato('tercio', 'Tercio', 3)]
  },
  { id: 'vermut', name: 'Vermut', category: 'Vermouth', archived: false, formats: [formato('vaso', 'Vaso', 2)] }
];
const local = (id: string, name: string): VenueView => ({
  id,
  name,
  type: 'Bar',
  locality: null,
  latitude: null,
  longitude: null,
  archived: false,
  canEdit: true,
  mayor: null,
  visits: 1,
  lastVisit: new Date().toISOString()
});
const grupo: GroupView = {
  id: 'pena',
  name: 'Peña',
  description: null,
  inviteCode: 'ABCDEFGH',
  isAdmin: true,
  members: [
    { person: ANA, role: 'Admin', isMe: true },
    { person: LUIS, role: 'Member', isMe: false }
  ]
};

let conFotos = true;
let feed: FeedView,
  inicio: HomeView,
  grupos: GroupView[],
  peticiones: { metodo: string; ruta: string; cuerpo: Record<string, unknown> }[],
  responder: ((ruta: string, metodo: string) => Response | Promise<Response> | undefined) | undefined;
const json = (v: unknown, status = 200) =>
  new Response(v === null ? null : JSON.stringify(v), { status, headers: { 'content-type': 'application/json' } });
const escrituras = () => peticiones.filter(p => p.metodo !== 'GET');

beforeEach(() => {
  localStorage.clear();
  sessionStorage.clear();
  conFotos = true;
  [peticiones, responder, grupos] = [[], undefined, [grupo]];
  feed = { consumptions: [consumicion('de-luis')], notices: [], before: null };
  inicio = {
    quick: [
      { formatId: 'tercio', drinkName: 'Cerveza', formatName: 'Tercio', category: 'Beer', points: 3 },
      { formatId: 'vaso', drinkName: 'Vermut', formatName: 'Vaso', category: 'Vermouth', points: 2 }
    ],
    last: { formatId: 'tercio', drinkName: 'Cerveza', formatName: 'Tercio', category: 'Beer', points: 3 },
    venue: { id: 'pepe', name: 'Bar Pepe' },
    event: null,
    tonightPoints: 3,
    tonightDrinks: 1,
    limit,
    defaultGroupId: null
  };
  vi.stubGlobal(
    'fetch',
    vi.fn(async (url: string, { method, body }: RequestInit) => {
      const ruta = url.replace('/api', '');
      const cuerpo = body instanceof File ? { archivo: body.name } : body ? (JSON.parse(String(body)) as Record<string, unknown>) : {};
      const metodo = method!;
      peticiones.push({ metodo, ruta, cuerpo });
      const propia = responder?.(ruta, metodo);
      if (propia) return propia;
      if (metodo === 'DELETE') return json(null, 204);
      if (metodo === 'POST' && (ruta === '/consumiciones' || ruta.endsWith('/yo-tambien'))) {
        const nueva = consumicion('nueva', {
          person: ANA,
          isMine: true,
          formatId: String(cuerpo.formatId ?? 'tercio'),
          quantity: Number(cuerpo.quantity ?? 1),
          consumedAt: new Date().toISOString()
        });
        feed = { ...feed, consumptions: [nueva, ...feed.consumptions] };
        return json({
          consumption: nueva,
          unlocked: [{ code: 'x', name: 'Ruteros', description: '', unlockedAt: null, times: 1 }],
          limit
        } satisfies RecordResult);
      }
      if (ruta === '/rondas') return json({ id: 'ronda', consumptions: [consumicion('1'), consumicion('2')], unlocked: [] });
      if (ruta.startsWith('/rondas/balance')) return json({ people: [], nextToPay: ANA });
      if (ruta.startsWith('/actividad')) return json(feed);
      if (ruta.startsWith('/ranking'))
        return json([
          { position: 1, person: LUIS, isMe: false, points: 30, drinks: 9, nights: 2, favoriteDrink: 'Cerveza', gap: 0 },
          { position: 2, person: ANA, isMe: true, points: 18, drinks: 6, nights: 2, favoriteDrink: 'Vermut', gap: 12 }
        ]);
      return json(
        (
          {
            '/inicio': inicio,
            '/bebidas': bebidas,
            '/locales': [local('pepe', 'Bar Pepe'), local('paco', 'Casa Paco')],
            '/grupos': grupos
          } as Record<string, unknown>
        )[ruta] ?? {}
      );
    })
  );
});

function abrir(hash = '#/') {
  location.hash = hash;
  sesionAbierta(true);
  return render(<App cliente={crearCliente()} inicial={{ ...ANA, isAdmin: false, hasPhotos: conFotos }} mensaje="" />);
}

test('repetir la última es un toque, se ve antes de que conteste el servidor y se puede deshacer', async () => {
  let contestar!: () => void;
  const espera = new Promise<void>(r => {
    contestar = r;
  });
  const { fetch } = globalThis;
  vi.stubGlobal('fetch', async (url: string, o: RequestInit) => {
    if (o.method === 'POST') await espera;
    return fetch(url, o);
  });
  abrir();
  await screen.findByText('Bar Pepe', { selector: 'li a' });
  await userEvent.click(screen.getByText('Repetir: Cerveza, tercio'));
  expect(await screen.findByText('Guardando…')).toBeTruthy(); // Ya está en la lista.
  expect(screen.getByText('6').parentElement!.textContent).toContain('6 puntos');
  await act(async () => {
    contestar();
  });
  expect(await screen.findByText('Cerveza en Bar Pepe: +3 puntos')).toBeTruthy();
  expect(screen.getByText('Logro: Ruteros')).toBeTruthy();
  expect(escrituras()).toMatchObject([
    { ruta: '/consumiciones', cuerpo: { formatId: 'tercio', quantity: 1, venueId: 'pepe', at: null, confirmed: false } }
  ]);
  await userEvent.click(screen.getByText('Deshacer'));
  expect(escrituras().at(-1)).toMatchObject({ metodo: 'DELETE', ruta: '/consumiciones/nueva' });
});

test('la casa de otra persona no lleva a su ficha', async () => {
  feed = { ...feed, consumptions: [consumicion('en-casa', { venueName: 'Una casa', isVenuePrivate: true })] };
  responder = ruta => {
    if (ruta === '/noches') return json([{ date: '2026-12-12', points: 6, drinks: 2, standardUnits: 2.6, venues: 2 }]);
    if (!ruta.startsWith('/noches/')) return undefined;
    const parada = { venueId: 'pepe', from: '2026-12-12T21:00:00Z', to: '2026-12-12T21:00:00Z', points: 3, drinks: ['Cerveza'] };
    const stops = [
      { ...parada, venueName: 'Una casa', isPrivate: true },
      { ...parada, venueName: 'Bar Pepe', isPrivate: false }
    ];
    return json({ date: '2026-12-12', points: 6, drinks: 2, standardUnits: 2.6, stops });
  };
  const { unmount } = abrir();
  expect((await screen.findByText(/en una casa$/)).querySelector('a')).toBeNull();
  unmount();
  abrir('#/ruta');
  expect((await screen.findByText('Una casa')).closest('a')).toBeNull();
  expect(screen.getAllByText('Bar Pepe').some(e => e.closest('.camino a'))).toBe(true);
});

test('dos toques seguidos solo apuntan una', async () => {
  abrir();
  const boton = await screen.findByText('Repetir: Cerveza, tercio');
  await act(async () => {
    boton.click();
    boton.click();
  });
  await screen.findByText('Deshacer');
  expect(escrituras()).toHaveLength(1);
});

test('si el servidor duda de un doble toque, pregunta y lo repite confirmado', async () => {
  let veces = 0;
  responder = (ruta, metodo) =>
    metodo === 'POST' && ruta === '/consumiciones' && veces++ === 0 ? json({ detail: 'Acabas de apuntar lo mismo.' }, 409) : undefined;
  abrir();
  await userEvent.click(await screen.findByText('Repetir: Cerveza, tercio'));
  await screen.findByText('Acabas de apuntar lo mismo.');
  expect(screen.queryByText('Guardando…')).toBeNull();
  await userEvent.click(screen.getByText('Apuntar otra'));
  await screen.findByText('Deshacer');
  expect(escrituras().map(p => p.cuerpo.confirmed)).toEqual([false, true]);
});

test('si falla, se quita de la lista y se dice por qué', async () => {
  responder = (_, metodo) => (metodo === 'POST' ? json({ detail: 'La base de datos no responde.' }, 500) : undefined);
  abrir();
  await userEvent.click(await screen.findByText('Repetir: Cerveza, tercio'));
  expect(await screen.findByText('La base de datos no responde.')).toBeTruthy();
  expect(screen.queryByText('Guardando…')).toBeNull();
  expect(screen.getByText('3').parentElement!.textContent).toContain('3 puntos');
});

test('desde el botón central: bebida, formato y guardar', async () => {
  abrir('#/ranking');
  await userEvent.click(await screen.findByRole('button', { name: 'Apuntar' }));
  const hoja = within(await screen.findByRole('dialog', { hidden: true }));
  await userEvent.type(await hoja.findByLabelText('Buscar bebida'), 'cerv');
  await userEvent.click(hoja.getAllByText('Cerveza').at(-1)!);
  const formatos = within(await screen.findByRole('dialog', { hidden: true }));
  expect(formatos.getByText('Bar Pepe').closest('button')!.getAttribute('aria-pressed')).toBe('true'); // El último local ya viene puesto.
  await userEvent.click(formatos.getByText('Tercio'));
  await userEvent.click(formatos.getByText('Casa Paco'));
  await userEvent.click(formatos.getByText('Guardar +3'));
  await waitFor(() =>
    expect(escrituras()).toMatchObject([
      { ruta: '/consumiciones', cuerpo: { formatId: 'tercio', quantity: 1, venueId: 'paco', price: null } }
    ])
  );
  expect(screen.queryByRole('dialog', { hidden: true })).toBeNull();
});

test('¡Yo también! clona la del amigo con un toque', async () => {
  abrir();
  await userEvent.click(await screen.findByText('¡Yo también! +1'));
  await screen.findByText('Deshacer');
  expect(escrituras()).toMatchObject([{ ruta: '/consumiciones/de-luis/yo-tambien', cuerpo: { confirmed: false } }]);
});

test('reaccionar se ve al momento y, si falla, vuelve a como estaba', async () => {
  responder = (ruta, metodo) =>
    metodo === 'PUT' && ruta.endsWith('/reaccion') ? json({ detail: 'Esa consumición ya no existe.' }, 404) : undefined;
  abrir();
  await userEvent.click(await screen.findByRole('button', { name: 'Fuego' }));
  expect(await screen.findByText('Esa consumición ya no existe.')).toBeTruthy();
  expect(escrituras()).toMatchObject([{ cuerpo: { type: 'Fire' } }]);
  expect(screen.getByRole('button', { name: 'Fuego' }).getAttribute('aria-pressed')).toBe('false');
});

test('una ronda exige a alguien más y recuerda la mesa', async () => {
  abrir();
  await userEvent.click(await screen.findByText('Invitar ronda'));
  await userEvent.click(
    await within(await screen.findByRole('dialog', { hidden: true })).findByText('Vermut', { selector: '.catalogo span' })
  );
  const hoja = within(await screen.findByRole('dialog', { hidden: true }));
  expect(await hoja.findByText('Según lo apuntado, le toca pagar a ti.')).toBeTruthy();
  await userEvent.click(hoja.getByText('Apuntar ronda'));
  expect(await hoja.findByText('Elige al menos a otra persona.')).toBeTruthy();
  await userEvent.click(hoja.getByText('Todos'));
  await userEvent.type(hoja.getByLabelText('Coste de la ronda, en € (opcional)'), '5,60');
  await userEvent.click(hoja.getByText('Apuntar ronda'));
  expect(await screen.findByText('Ronda para 2 apuntada')).toBeTruthy();
  expect(escrituras()).toMatchObject([
    { ruta: '/rondas', cuerpo: { formatId: 'vaso', people: ['ana', 'luis'], groupId: 'pena', venueId: 'pepe', totalCost: 5.6 } }
  ]);
  expect(JSON.parse(localStorage.getItem('ronda-pena')!)).toEqual(['ana', 'luis']);
});

test('se añade una foto a lo propio, se ve y se puede quitar', async () => {
  const mia = consumicion('mia', { person: ANA, isMine: true });
  feed = { ...feed, consumptions: [mia, consumicion('de-luis', { photoId: 'f-luis' })] };
  responder = (ruta, metodo) => {
    if (!ruta.endsWith('/foto')) return undefined;
    feed = { ...feed, consumptions: [{ ...mia, photoId: metodo === 'PUT' ? 'f-mia' : null }, ...feed.consumptions.slice(1)] };
    return json(feed.consumptions[0]);
  };
  abrir();
  const deLuis = await screen.findByLabelText('Foto de Luis: Cerveza');
  expect(deLuis.querySelector('img')!.getAttribute('src')).toBe('/api/consumiciones/de-luis/foto/f-luis/miniatura');
  expect(screen.getAllByText('Foto')).toHaveLength(1); // Solo en la suya.
  await userEvent.upload(screen.getByLabelText('Foto de Cerveza'), new File(['x'], 'cana.jpg', { type: 'image/jpeg' }));
  await userEvent.click(await screen.findByLabelText('Foto tuya: Cerveza'));
  expect(escrituras()).toEqual([{ metodo: 'PUT', ruta: '/consumiciones/mia/foto', cuerpo: { archivo: 'cana.jpg' } }]);
  expect(screen.queryByText('Foto')).toBeNull();
  await userEvent.click(screen.getByText('Quitar'));
  expect(await screen.findByText('Foto')).toBeTruthy();
  expect(escrituras().at(-1)).toMatchObject({ metodo: 'DELETE', ruta: '/consumiciones/mia/foto' });
});

test('si la foto no vale se dice por qué, y sin almacén no se ofrece', async () => {
  feed = { ...feed, consumptions: [consumicion('mia', { person: ANA, isMine: true })] };
  responder = (ruta, metodo) => (metodo === 'PUT' && ruta.endsWith('/foto') ? json({ detail: 'La foto está dañada.' }, 400) : undefined);
  const { unmount } = abrir();
  await userEvent.upload(await screen.findByLabelText('Foto de Cerveza'), new File(['x'], 'cana.jpg', { type: 'image/jpeg' }));
  expect(await screen.findByText('La foto está dañada.')).toBeTruthy();
  expect(screen.getByText('Foto')).toBeTruthy(); // Se puede repetir.
  unmount();
  conFotos = false;
  abrir();
  await screen.findByText('Tú');
  expect(screen.queryByText('Foto')).toBeNull();
});

test('sin grupos, la ronda explica qué falta', async () => {
  grupos = [];
  abrir();
  await userEvent.click(await screen.findByText('Invitar ronda'));
  await userEvent.click(
    await within(await screen.findByRole('dialog', { hidden: true })).findByText('Vermut', { selector: '.catalogo span' })
  );
  expect(await screen.findByText('Crea uno o entra con un código')).toBeTruthy();
});

test('el ranking dice cuánto falta y se filtra', async () => {
  abrir('#/ranking');
  expect(await screen.findByText(/a 12 puntos del 1\.º/)).toBeTruthy();
  await userEvent.click(screen.getByText('Esta noche'));
  await userEvent.selectOptions(screen.getByLabelText('Tipo de bebida'), 'Shot');
  expect(await screen.findByRole('heading', { name: 'Rey de los chupitos' })).toBeTruthy();
  await waitFor(() => expect(peticiones.at(-1)!.ruta).toBe('/ranking?periodo=Tonight&categoria=Shot'));
});

test('el aviso personal informa sin impedir nada', async () => {
  inicio.limit = { units: 5.2, spent: 0, unitsLimit: 5, budget: null, period: 'Night', level: 'Over' };
  abrir();
  expect(await screen.findByText('5,2 de 5 UBE esta noche: has pasado tu aviso')).toBeTruthy();
  expect(screen.getByText('Repetir: Cerveza, tercio').closest('button')!.disabled).toBe(false);
});

test('un fallo al cargar deja reintentar, y salir ofrece entrar otra vez', async () => {
  vi.spyOn(console, 'error').mockImplementation(() => {});
  responder = ruta => (ruta === '/inicio' ? json({ detail: 'MySQL está descansando.' }, 500) : undefined);
  abrir();
  expect(await screen.findByText('MySQL está descansando.')).toBeTruthy();
  responder = undefined;
  await userEvent.click(screen.getByText('Reintentar'));
  expect(await screen.findByRole('heading', { name: 'Esta noche' })).toBeTruthy();
  await userEvent.click(screen.getByRole('button', { name: 'Salir' }));
  expect(await screen.findByText('Entrar con el SSO')).toBeTruthy();
});

test('si la sesión caduca, se vuelve a la misma página', async () => {
  vi.spyOn(console, 'error').mockImplementation(() => {});
  responder = () => json({}, 401);
  abrir('#/ruta');
  await waitFor(() => expect(sessionStorage.getItem('volver')).toBe('#/ruta'));
  await act(async () => {
    history.replaceState(null, '', '/');
  });
  expect(atenderVuelta(true)).toBe('');
  expect(location.hash).toBe('#/ruta');
  history.replaceState(null, '', '#/acceso/sin-permiso');
  expect(atenderVuelta(false)).toContain('no tiene acceso a DrinkTrack');
});
