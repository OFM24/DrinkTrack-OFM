import { expect, test } from 'vitest';
import type { ConsumptionView, NoticeView } from '../src/api.gen';
import { ordenar } from '../src/apuntar/Actividad';
import { reaccionar } from '../src/apuntar/optimista';
import { contiene, deCampo, hace, leerNumero, paraCampo, plural } from '../src/textos';

const c = (id: string, consumedAt: string, roundId: string | null = null) => ({ id, consumedAt, roundId }) as ConsumptionView;

test('la actividad mezcla por fecha y junta cada ronda', () => {
  const entradas = ordenar(
    [
      c('a', '2026-12-12T22:00:00Z'),
      c('b', '2026-12-12T21:00:00Z', 'r'),
      c('d', '2026-12-12T21:00:00Z', 'r'),
      c('e', '2026-12-12T20:00:00Z')
    ],
    [{ id: 'n', at: '2026-12-12T21:30:00Z' } as NoticeView]
  );
  const resumen = entradas.map(e => {
    if (e.tipo === 'una') return e.c.id;
    return e.tipo === 'ronda' ? e.todas.map(x => x.id).join('+') : e.n.id;
  });
  expect(resumen).toEqual(['a', 'n', 'b+d', 'e']);
});

test('una reacción por persona: otra la cambia y la misma la quita', () => {
  const inicial = [{ type: 'Fire' as const, count: 2, mine: true }];
  expect(reaccionar(inicial, 'Fire')).toEqual({ queda: null, reacciones: [{ type: 'Fire', count: 1, mine: false }] });
  expect(reaccionar(inicial, 'Clap')).toEqual({
    queda: 'Clap',
    reacciones: [
      { type: 'Fire', count: 1, mine: false },
      { type: 'Clap', count: 1, mine: true }
    ]
  });
  expect(reaccionar([{ type: 'Fire', count: 1, mine: true }], 'Fire').reacciones).toEqual([]);
  expect(reaccionar([{ type: 'Fire', count: 1, mine: false }], 'Fire').reacciones).toEqual([{ type: 'Fire', count: 2, mine: true }]);
});

test('textos y números', () => {
  const ahora = Date.parse('2026-12-12T22:00:00Z');
  expect(['2026-12-12T21:59:50Z', '2026-12-12T21:57:00Z', '2026-12-12T19:00:00Z'].map(t => hace(t, ahora))).toEqual([
    'ahora',
    'hace 3 min',
    'hace 3 h'
  ]);
  expect([plural(1, 'punto'), plural(2, 'punto'), plural(3, 'vez', 'veces')]).toEqual(['1 punto', '2 puntos', '3 veces']);
  expect([leerNumero(' 2,50 '), leerNumero('')]).toEqual([2.5, null]);
  expect(() => leerNumero('dos', 'El precio')).toThrow('El precio debe ser un número.');
  expect(contiene('Café Peña', ' pena')).toBe(true);
  expect(deCampo(paraCampo(new Date('2026-07-01T20:15:00Z')))).toBe('2026-07-01T20:15:00.000Z');
});
