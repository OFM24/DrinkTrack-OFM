import { Boton, Icono, numero } from '@ofm24/ui';
import { useSuspenseQuery } from '@tanstack/react-query';
import { useState } from 'react';
import { Link } from 'react-router';
import { Actividad } from '../apuntar/Actividad';
import { useApuntador } from '../apuntar/Apuntador';
import { Rapidas } from '../apuntar/Hoja';
import { Dibujo } from '../iconos';
import { consultas } from '../servidor';
import { plural } from '../textos';
import { Aviso, ElegirGrupo } from './comunes';

export function Inicio() {
  const { data: h } = useSuspenseQuery(consultas.inicio);
  const { apuntar, abrirHoja } = useApuntador();
  const [grupo, setGrupo] = useState(h.defaultGroupId ?? '');
  // La última ya tiene su botón grande.
  const rapidas = h.quick.filter(q => q.formatId !== h.last?.formatId).slice(0, 4);
  return (
    <>
      <section className="panel esta-noche">
        <div className="fila">
          <h1 className="crece">Esta noche</h1>
          <p>
            <strong>{numero(h.tonightPoints)}</strong> {h.tonightPoints === 1 ? 'punto' : 'puntos'}{' '}
            <span className="suave">· {plural(h.tonightDrinks, 'bebida')}</span>
          </p>
        </div>
        {(h.venue || h.event) && (
          <p className="suave pequeno donde">
            {h.venue && (
              <span>
                <Dibujo nombre="sitio" /> {h.venue.name}
              </span>
            )}
            {h.event && (
              <Link to={`/eventos/${h.event.id}`}>
                <Dibujo nombre="calendario" /> {h.event.name}
              </Link>
            )}
          </p>
        )}
        <Aviso limite={h.limit} />
        {h.last && (
          <Boton
            variante="principal"
            className="repetir"
            onClick={() => {
              void apuntar(h.last!);
            }}
          >
            <Icono nombre="sincronizar" />
            <span>
              Repetir: {h.last.drinkName}, {h.last.formatName.toLowerCase()}
            </span>
            <span className="mas">+{h.last.points}</span>
          </Boton>
        )}
        <Rapidas opciones={rapidas} alPulsar={q => apuntar(q)} />
        <div className="dos-botones">
          <Boton onClick={() => abrirHoja('propia')}>
            <Icono nombre="mas" />
            Otra bebida
          </Boton>
          <Boton onClick={() => abrirHoja('ronda')}>
            <Dibujo nombre="personas" />
            Invitar ronda
          </Boton>
        </div>
      </section>
      <div className="fila">
        <h2 className="crece corto">Actividad</h2>
        <div className="de-quien">
          <ElegirGrupo valor={grupo} alCambiar={setGrupo} />
        </div>
      </div>
      <Actividad
        ambito={{ grupo: grupo || undefined }}
        vacio={
          <p>
            Aún no hay nada apuntado. Apunta la primera, o <Link to="/grupos">crea un grupo</Link> e invita a tu gente.
          </p>
        }
      />
    </>
  );
}
