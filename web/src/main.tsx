import { StrictMode } from 'react';
import { createRoot } from 'react-dom/client';
import { App } from './App';
import type { SessionView } from './api.gen';
import { api, crearCliente, sesionAbierta } from './servidor';
import { atenderVuelta } from './sesion';
import './estilos.css';

const yo = await api<SessionView>('GET', '/sesion').catch(() => null); // Sin sesión se ofrece entrar.
sesionAbierta(yo !== null);
const mensaje = atenderVuelta(yo !== null);
createRoot(document.getElementById('app')!).render(
  <StrictMode>
    <App cliente={crearCliente()} inicial={yo} mensaje={mensaje} />
  </StrictMode>
);
