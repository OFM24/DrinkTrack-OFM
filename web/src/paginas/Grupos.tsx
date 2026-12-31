import { Boton, Campo, Dialogo, Etiqueta, Icono, Menu, Tabla, Vacio, avisar, useDialogo } from '@ofm24/ui';
import { useQuery, useSuspenseQuery } from '@tanstack/react-query';
import { Link, useNavigate, useParams } from 'react-router';
import type { GroupData, GroupView, MemberView } from '../api.gen';
import { Actividad } from '../apuntar/Actividad';
import { useApuntador } from '../apuntar/Apuntador';
import { Confirmar } from '../dialogos';
import { Dibujo } from '../iconos';
import { api, consultas, type Ambito } from '../servidor';
import { useYo } from '../sesion';
import { plural, texto } from '../textos';
import { Pestanas, Posiciones, Titulo } from './comunes';

export function Grupos() {
  const { data: grupos } = useSuspenseQuery(consultas.grupos);
  const [dialogo, abrir] = useDialogo();
  return (
    <>
      <Pestanas />
      <Titulo>Grupos</Titulo>
      <div className="fila">
        <Boton variante="principal" onClick={() => abrir(<Editar />)}>
          <Icono nombre="mas" />
          Crear grupo
        </Boton>
        <Boton onClick={() => abrir(<Entrar />)}>Entrar con un código</Boton>
      </div>
      {grupos.length === 0 ? (
        <Vacio>
          <p>Con un grupo tenéis vuestro ranking, vuestra actividad y la cuenta de quién debe rondas. Solo lo ven sus miembros.</p>
        </Vacio>
      ) : (
        <ul className="panel lista">
          {grupos.map(g => (
            <li key={g.id}>
              <Link className="fila-enlace" to={`/grupos/${g.id}`}>
                <span>
                  <strong>{g.name}</strong>
                  <span className="suave pequeno bloque-linea">
                    {plural(g.members.length, 'miembro')}
                    {g.description && ` · ${g.description}`}
                  </span>
                </span>
                <Icono nombre="seguir" />
              </Link>
            </li>
          ))}
        </ul>
      )}
      {dialogo}
    </>
  );
}

const compartir = async (g: GroupView) => {
  const text = `Entra en «${g.name}» en DrinkTrack con el código ${g.inviteCode}: ${location.origin}/#/grupos`;
  if (navigator.share) return navigator.share({ text }).catch(() => {}); // Cancelar no es un error.
  await navigator.clipboard.writeText(text);
  avisar('Invitación copiada.');
};

export function Grupo() {
  const { id = '' } = useParams();
  const { data: g } = useSuspenseQuery(consultas.grupo(id));
  const { data: filas } = useQuery(consultas.ranking({ grupo: id }, 'Month', ''));
  const [dialogo, abrir] = useDialogo();
  const { abrirHoja } = useApuntador();
  const yo = useYo();
  const navegar = useNavigate();
  const salir = async () => {
    await api('DELETE', `/grupos/${id}/miembros/${yo.id}`);
    await navegar('/grupos');
  };
  const cambiarCodigo = async () => {
    await api('POST', `/grupos/${id}/codigo`);
    avisar('El código anterior ya no vale.');
  };
  const sacar = (m: MemberView) =>
    abrir(
      <Confirmar
        titulo="Sacar del grupo"
        texto={`${m.person.alias} dejará de ver el grupo. Lo que apuntó se conserva.`}
        boton="Sacar"
        enviar={() => api('DELETE', `/grupos/${id}/miembros/${m.person.id}`)}
      />
    );
  const cambiarRol = (m: MemberView) =>
    api('PUT', `/grupos/${id}/miembros/${m.person.id}`, { role: m.role === 'Admin' ? 'Member' : 'Admin' });
  const deMiembro = (m: MemberView) => [
    { texto: m.role === 'Admin' ? 'Quitar administrador' : 'Hacer administrador', alPulsar: () => cambiarRol(m) },
    !m.isMe && { texto: 'Sacar del grupo', icono: 'borrar' as const, peligro: true, alPulsar: () => sacar(m) }
  ];
  // Quien se va el último se lleva el grupo.
  const despedida =
    g.members.length === 1
      ? {
          titulo: 'Borrar el grupo',
          boton: 'Borrar',
          texto: 'Eres la última persona: se borra con sus eventos y sus resúmenes. Lo que apuntaste se conserva.'
        }
      : {
          titulo: 'Salir del grupo',
          boton: 'Salir',
          texto: 'Dejarás de ver su ranking y su actividad. Para volver necesitarás el código.'
        };
  const delGrupo = [
    g.isAdmin && { texto: 'Editar', icono: 'editar' as const, alPulsar: () => abrir(<Editar grupo={g} />) },
    g.isAdmin && { texto: 'Cambiar el código', icono: 'sincronizar' as const, alPulsar: cambiarCodigo },
    { texto: despedida.titulo, icono: 'salir' as const, peligro: true, alPulsar: () => abrir(<Confirmar {...despedida} enviar={salir} />) }
  ];
  return (
    <>
      <Titulo volver="/grupos" extra={<Menu etiqueta="Más acciones del grupo" opciones={delGrupo} />}>
        {g.name}
      </Titulo>
      {g.description && <p>{g.description}</p>}
      <div className="panel relleno fila">
        <div className="crece">
          <p className="suave pequeno">Código para entrar</p>
          <p className="codigo">
            {g.inviteCode.slice(0, 4)} {g.inviteCode.slice(4)}
          </p>
        </div>
        <Boton onClick={() => compartir(g)}>
          <Icono nombre="fuera" />
          Invitar
        </Boton>
      </div>
      <Balance
        ambito={{ grupo: id }}
        extra={
          <Boton onClick={() => abrirHoja('ronda')}>
            <Dibujo nombre="personas" />
            Invitar a una ronda
          </Boton>
        }
      />
      <h2>Este mes</h2>
      {filas?.length ? <Posiciones filas={filas} /> : <p className="suave">Nadie ha apuntado nada este mes.</p>}
      <h2>Miembros</h2>
      <ul className="panel lista">
        {g.members.map(m => (
          <li key={m.person.id} className="fila">
            <span className="crece corto">
              {m.person.alias}
              {m.isMe && ' (tú)'}
            </span>
            {m.role === 'Admin' && <Etiqueta>Administra</Etiqueta>}
            {!m.isMe && <Link to={`/cara-a-cara/${m.person.id}`}>Cara a cara</Link>}
            {g.isAdmin && <Menu etiqueta={`Más acciones de ${m.person.alias}`} opciones={deMiembro(m)} />}
          </li>
        ))}
      </ul>
      <h2>Actividad</h2>
      <Actividad ambito={{ grupo: id }} />
      {dialogo}
    </>
  );
}

/** Quién ha puesto y quién debe. Sin rondas no sale nada, salvo la invitación a hacer la primera. */
export function Balance({ ambito, extra }: { ambito: Ambito; extra?: React.ReactNode }) {
  const { data: b } = useQuery(consultas.balance(ambito));
  const yo = useYo();
  if (!b || (b.people.every(p => p.rounds === 0) && !extra)) return null;
  const conRondas = b.people.filter(p => p.given || p.received);
  return (
    <>
      <div className="fila">
        <h2 className="crece corto">Rondas</h2>
        {extra}
      </div>
      {b.nextToPay && (
        <p className="panel aviso">
          {b.nextToPay.id === yo.id ? (
            'Te toca pagar la siguiente.'
          ) : (
            <>
              Le toca pagar a <strong>{b.nextToPay.alias}</strong>.
            </>
          )}
        </p>
      )}
      {conRondas.length > 0 ? (
        <Tabla columnas={['Quién', 'Pagó', 'Recibió', 'Saldo']} movil="tabla">
          {conRondas.map(p => (
            <tr key={p.person.id}>
              <td>{p.isMe ? 'Tú' : p.person.alias}</td>
              <td>{p.given}</td>
              <td>{p.received}</td>
              <td>
                <strong>{p.net > 0 ? `+${p.net}` : p.net}</strong>
              </td>
            </tr>
          ))}
        </Tabla>
      ) : (
        <p className="suave">Aún no hay rondas. Al apuntarlas, aquí se ve a quién le toca.</p>
      )}
    </>
  );
}

function Editar({ grupo: g }: { grupo?: GroupView }) {
  const navegar = useNavigate();
  return (
    <Dialogo
      titulo={g ? 'Editar el grupo' : 'Crear un grupo'}
      boton="Guardar"
      enviar={async datos => {
        const guardado = await api<GroupView>(g ? 'PUT' : 'POST', g ? `/grupos/${g.id}` : '/grupos', {
          name: texto(datos, 'nombre'),
          description: texto(datos, 'descripcion') || null
        } satisfies GroupData);
        if (!g) void navegar(`/grupos/${guardado.id}`);
      }}
    >
      <Campo texto="Nombre">
        <input name="nombre" required maxLength={60} autoComplete="off" placeholder="Peña, amigos del pueblo…" defaultValue={g?.name} />
      </Campo>
      <Campo texto="Descripción (opcional)">
        <input name="descripcion" maxLength={300} autoComplete="off" defaultValue={g?.description ?? ''} />
      </Campo>
    </Dialogo>
  );
}

function Entrar() {
  const navegar = useNavigate();
  return (
    <Dialogo
      titulo="Entrar con un código"
      boton="Entrar"
      enviar={async datos => {
        const g = await api<GroupView>('POST', '/grupos/entrar', { code: texto(datos, 'codigo') });
        void navegar(`/grupos/${g.id}`);
      }}
    >
      <Campo texto="Código">
        <input name="codigo" required autoComplete="off" autoCapitalize="characters" spellCheck={false} maxLength={12} />
      </Campo>
    </Dialogo>
  );
}
