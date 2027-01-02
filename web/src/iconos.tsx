// Los que UI-OFM no trae. Lucide 0.460.0, licencia ISC: https://lucide.dev/license. El vaso de chupito y la botella son propios.
import type { ReactNode } from 'react';
import type { DrinkCategory } from './api.gen';

const DIBUJOS = {
  cerveza: (
    <>
      <path d="M17 11h1a3 3 0 0 1 0 6h-1" />
      <path d="M9 12v6" />
      <path d="M13 12v6" />
      <path d="M14 7.5c-1 0-1.44.5-3 .5s-2-.5-3-.5-1.72.5-2.5.5a2.5 2.5 0 0 1 0-5c.78 0 1.57.5 2.5.5S9.44 2 11 2s2 1.5 3 1.5 1.72-.5 2.5-.5a2.5 2.5 0 0 1 0 5c-.78 0-1.5-.5-2.5-.5Z" />
      <path d="M5 8v12a2 2 0 0 0 2 2h8a2 2 0 0 0 2-2V8" />
    </>
  ),
  vino: (
    <>
      <path d="M8 22h8" />
      <path d="M7 10h10" />
      <path d="M12 15v7" />
      <path d="M12 15a5 5 0 0 0 5-5c0-2-.5-4-2-8H9c-1.5 4-2 6-2 8a5 5 0 0 0 5 5Z" />
    </>
  ),
  copa: (
    <>
      <path d="M8 22h8" />
      <path d="M12 11v11" />
      <path d="m19 3-7 8-7-8Z" />
    </>
  ),
  chupito: (
    <>
      <path d="M6 4h12l-2 16H8Z" />
      <path d="M7 11h10" />
    </>
  ),
  botella: (
    <>
      <path d="M10 2h4v5l2 4v9a2 2 0 0 1-2 2h-4a2 2 0 0 1-2-2v-9l2-4Z" />
      <path d="M8 14h8" />
    </>
  ),
  camara: (
    <>
      <path d="M14.5 4h-5L7 7H4a2 2 0 0 0-2 2v9a2 2 0 0 0 2 2h16a2 2 0 0 0 2-2V9a2 2 0 0 0-2-2h-3l-2.5-3z" />
      <circle cx="12" cy="13" r="3" />
    </>
  ),
  sitio: (
    <>
      <path d="M20 10c0 4.993-5.539 10.193-7.399 11.799a1 1 0 0 1-1.202 0C9.539 20.193 4 14.993 4 10a8 8 0 0 1 16 0" />
      <circle cx="12" cy="10" r="3" />
    </>
  ),
  persona: (
    <>
      <path d="M19 21v-2a4 4 0 0 0-4-4H9a4 4 0 0 0-4 4v2" />
      <circle cx="12" cy="7" r="4" />
    </>
  ),
  personas: (
    <>
      <path d="M16 21v-2a4 4 0 0 0-4-4H6a4 4 0 0 0-4 4v2" />
      <circle cx="9" cy="7" r="4" />
      <path d="M22 21v-2a4 4 0 0 0-3-3.87" />
      <path d="M16 3.13a4 4 0 0 1 0 7.75" />
    </>
  ),
  calendario: (
    <>
      <path d="M8 2v4" />
      <path d="M16 2v4" />
      <rect width="18" height="18" x="3" y="4" rx="2" />
      <path d="M3 10h18" />
    </>
  ),
  corona: (
    <>
      <path d="M11.562 3.266a.5.5 0 0 1 .876 0L15.39 8.87a1 1 0 0 0 1.516.294L21.183 5.5a.5.5 0 0 1 .798.519l-2.834 10.246a1 1 0 0 1-.956.734H5.81a1 1 0 0 1-.957-.734L2.02 6.02a.5.5 0 0 1 .798-.519l4.276 3.664a1 1 0 0 0 1.516-.294z" />
      <path d="M5 21h14" />
    </>
  )
} satisfies Record<string, ReactNode>;

export type NombreDibujo = keyof typeof DIBUJOS;
export const Dibujo = ({ nombre }: { nombre: NombreDibujo }) => (
  <svg className="icono" viewBox="0 0 24 24" aria-hidden="true">
    {DIBUJOS[nombre]}
  </svg>
);

const DE_CATEGORIA: Record<DrinkCategory, NombreDibujo> = {
  Beer: 'cerveza',
  Wine: 'vino',
  Vermouth: 'vino',
  Cider: 'botella',
  Mixed: 'copa',
  Shot: 'chupito',
  Liqueur: 'copa'
};
export const IconoBebida = ({ categoria }: { categoria: DrinkCategory }) => <Dibujo nombre={DE_CATEGORIA[categoria]} />;
