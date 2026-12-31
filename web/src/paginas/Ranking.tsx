import { Lista, Vacio } from '@ofm24/ui';
import { useQuery } from '@tanstack/react-query';
import { useState } from 'react';
import type { DrinkCategory, RankingRow, TimePeriod } from '../api.gen';
import { consultas } from '../servidor';
import { CATEGORIAS, PERIODOS, REYES } from '../textos';
import { ElegirGrupo, Opciones, Pestanas, Posiciones, Titulo } from './comunes';

export function Ranking() {
  const [grupo, setGrupo] = useState(localStorage.getItem('ranking-grupo') ?? '');
  const [periodo, setPeriodo] = useState<TimePeriod>('Month');
  const [categoria, setCategoria] = useState<DrinkCategory | ''>('');
  const elegir = (id: string) => {
    localStorage.setItem('ranking-grupo', id);
    setGrupo(id);
  };
  // Al cambiar de filtro se sigue viendo lo anterior hasta que llega lo nuevo.
  const { data: filas, error } = useQuery({
    ...consultas.ranking({ grupo: grupo || undefined }, periodo, categoria),
    placeholderData: previas => previas
  });
  return (
    <>
      <Pestanas />
      <Titulo>{categoria ? REYES[categoria] : 'Ranking'}</Titulo>
      <Opciones nombre="Periodo" opciones={PERIODOS} valor={periodo} alCambiar={setPeriodo} />
      <div className="campos">
        <ElegirGrupo valor={grupo} alCambiar={elegir} />
        <Lista
          aria-label="Tipo de bebida"
          opciones={[['', 'Todo'], ...Object.entries(CATEGORIAS)]}
          value={categoria}
          onChange={e => setCategoria(e.target.value as DrinkCategory | '')}
        />
      </div>
      <Resultado filas={filas} error={error} />
    </>
  );
}

function Resultado({ filas, error }: { filas: RankingRow[] | undefined; error: Error | null }) {
  if (error)
    return (
      <Vacio icono="alerta">
        <p>{error.message}</p>
      </Vacio>
    );
  if (!filas)
    return (
      <p className="suave" role="status">
        Cargando…
      </p>
    );
  if (filas.length === 0)
    return (
      <Vacio icono="trofeo">
        <p>Nadie ha apuntado nada en este periodo.</p>
      </Vacio>
    );
  return <Posiciones filas={filas} />;
}
