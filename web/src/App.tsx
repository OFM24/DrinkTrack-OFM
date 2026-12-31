import { Acceso, Avisos, Boton, Formulario, Icono, Vacio, mensajeDe } from '@ofm24/ui';
import { QueryClientProvider, useQueryErrorResetBoundary, type QueryClient } from '@tanstack/react-query';
import { Component, Suspense, useLayoutEffect, useMemo, useState, type ReactNode } from 'react';
import { Link, NavLink, Outlet, createHashRouter, useLocation } from 'react-router';
import { RouterProvider } from 'react-router/dom';
import type { SessionView } from './api.gen';
import { Apuntador, useApuntador } from './apuntar/Apuntador';
import { Dibujo } from './iconos';
import { Bebidas } from './paginas/Bebidas';
import { CaraACara } from './paginas/CaraACara';
import { Evento, Eventos } from './paginas/Eventos';
import { Grupo, Grupos } from './paginas/Grupos';
import { Inicio } from './paginas/Inicio';
import { Local, Ruta } from './paginas/Ruta';
import { Perfil } from './paginas/Perfil';
import { Ranking } from './paginas/Ranking';
import { Resumen } from './paginas/Resumen';
import { api, sesionAbierta } from './servidor';
import { SesionActual } from './sesion';

const SECCIONES = [
  ['/', 'Inicio'],
  ['/ranking', 'Ranking'],
  ['/eventos', 'Eventos'],
  ['/grupos', 'Grupos'],
  ['/ruta', 'Ruta y locales'],
  ['/perfil', 'Perfil']
] as const;
/** Abajo solo caben cuatro, con el botón de apuntar en medio. Cada una se queda marcada en las páginas a las que lleva. */
const ABAJO = [
  ['/', 'Inicio', <Icono nombre="casa" />, []],
  ['/ranking', 'Ranking', <Icono nombre="trofeo" />, ['/eventos', '/grupos']],
  ['/ruta', 'Ruta', <Dibujo nombre="sitio" />, ['/locales']],
  ['/perfil', 'Perfil', <Dibujo nombre="persona" />, ['/cara-a-cara', '/resumen', '/bebidas']]
] as const;

class Frontera extends Component<{ alReintentar: () => void; children: ReactNode }, { error: unknown }> {
  state = { error: null as unknown };
  static getDerivedStateFromError = (error: unknown) => ({ error });
  render() {
    if (this.state.error === null) return this.props.children;
    return (
      <Vacio icono="alerta">
        <p>{mensajeDe(this.state.error)}</p>
        <Boton
          onClick={() => {
            this.props.alReintentar();
            this.setState({ error: null });
          }}
        >
          Reintentar
        </Boton>
      </Vacio>
    );
  }
}

function Marco({ alSalir }: { alSalir: () => void }) {
  const { pathname } = useLocation();
  const { reset } = useQueryErrorResetBoundary();
  useLayoutEffect(() => {
    scrollTo(0, 0);
  }, [pathname]);
  const salir = async () => {
    await api('DELETE', '/sesion');
    alSalir();
  };
  return (
    <Apuntador>
      <header className="cabecera">
        <Link className="marca" to="/">
          <img src="/icono.svg" alt="" />
          DrinkTrack
        </Link>
        <nav aria-label="Principal">
          {SECCIONES.map(([destino, texto]) => (
            <NavLink key={destino} to={destino} end={destino === '/'}>
              {texto}
            </NavLink>
          ))}
        </nav>
        <Boton variante="enlace" className="solo-grande" onClick={salir}>
          <Icono nombre="salir" />
          Salir
        </Boton>
      </header>
      <Suspense
        fallback={
          <main>
            <p className="suave" role="status">
              Cargando…
            </p>
          </main>
        }
      >
        <main key={pathname} className="entra">
          <Frontera alReintentar={reset}>
            <Outlet context={salir} />
          </Frontera>
        </main>
      </Suspense>
      <Abajo pathname={pathname} />
    </Apuntador>
  );
}

function Abajo({ pathname }: { pathname: string }) {
  const { abrirHoja } = useApuntador();
  const enlaces = ABAJO.map(([destino, texto, icono, suyas]) => {
    const aqui = destino === '/' ? pathname === '/' : [destino, ...suyas].some(d => pathname.startsWith(d));
    return (
      <Link key={destino} to={destino} aria-current={aqui ? 'page' : undefined}>
        {icono}
        {texto}
      </Link>
    );
  });
  return (
    <nav className="abajo" aria-label="Secciones">
      {enlaces.slice(0, 2)}
      <Boton className="apuntar" onClick={() => abrirHoja('propia')}>
        <Icono nombre="mas" />
        <span>Apuntar</span>
      </Boton>
      {enlaces.slice(2)}
    </nav>
  );
}

export function App({ cliente, inicial, mensaje }: { cliente: QueryClient; inicial: SessionView | null; mensaje: string }) {
  const [yo, setYo] = useState(inicial);
  const router = useMemo(
    () =>
      createHashRouter([
        {
          element: (
            <Marco
              alSalir={() => {
                sesionAbierta(false);
                cliente.clear();
                setYo(null);
              }}
            />
          ),
          children: [
            { path: '/ranking', element: <Ranking /> },
            { path: '/eventos', element: <Eventos /> },
            { path: '/eventos/:id', element: <Evento /> },
            { path: '/grupos', element: <Grupos /> },
            { path: '/grupos/:id', element: <Grupo /> },
            { path: '/ruta', element: <Ruta /> },
            { path: '/locales/:id', element: <Local /> },
            { path: '/perfil', element: <Perfil alCambiar={alias => setYo(y => y && { ...y, alias })} /> },
            { path: '/cara-a-cara', element: <CaraACara /> },
            { path: '/cara-a-cara/:id', element: <CaraACara /> },
            { path: '/resumen', element: <Resumen /> },
            { path: '/bebidas', element: <Bebidas /> },
            { path: '*', element: <Inicio /> }
          ]
        }
      ]),
    [cliente]
  );
  return (
    <QueryClientProvider client={cliente}>
      {yo ? (
        <SesionActual value={yo}>
          <RouterProvider router={router} />
        </SesionActual>
      ) : (
        <Acceso titulo="DrinkTrack" lema="Lo que bebéis, a quién le toca pagar y quién manda en cada bar.">
          <Formulario
            mensaje={mensaje}
            enviar={() => {
              location.href = '/api/sso/entrar';
            }}
            pie={ocupado => (
              <Boton type="submit" variante="principal" disabled={ocupado}>
                Entrar con el SSO
              </Boton>
            )}
          />
        </Acceso>
      )}
      <Avisos />
    </QueryClientProvider>
  );
}
