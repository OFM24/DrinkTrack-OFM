// La foto de lo que se ha tomado cada uno. La guarda Drop, pero aquí no se nota: se pide y se envía siempre a DrinkTrack.
import { Boton, Dialogo, avisar, mensajeDe, useCerrar, useDialogo } from '@ofm24/ui';
import { useRef, useState } from 'react';
import type { ConsumptionView } from '../api.gen';
import { Dibujo } from '../iconos';
import { api, enviarFoto } from '../servidor';
import { useYo } from '../sesion';

const MAXIMO_MB = 50;
const direccion = (c: ConsumptionView, version: 'miniatura' | 'vista') => `/api/consumiciones/${c.id}/foto/${c.photoId}/${version}`;
const describir = (c: ConsumptionView) => `Foto ${c.isMine ? 'tuya' : `de ${c.person.alias}`}: ${c.drinkName}`;

/** Abre la cámara o la galería, según prefiera cada uno. */
export function PonerFoto({ c, alTerminar }: { c: ConsumptionView; alTerminar?: () => void }) {
  const entrada = useRef<HTMLInputElement>(null);
  const [enviando, setEnviando] = useState(false);
  if (!useYo().hasPhotos) return null;
  const enviar = async (foto: File | undefined) => {
    if (!foto) return;
    if (foto.size > MAXIMO_MB * 1024 * 1024) return avisar(`La foto ocupa demasiado: el máximo son ${MAXIMO_MB} MB.`, true);
    setEnviando(true);
    try {
      await enviarFoto(c.id, foto);
      avisar('Foto añadida.');
      alTerminar?.();
    } catch (error) {
      avisar(mensajeDe(error), true);
    } finally {
      setEnviando(false);
    }
  };
  return (
    <>
      <Boton className="poner-foto" disabled={enviando} onClick={() => entrada.current!.click()}>
        <Dibujo nombre="camara" />
        {enviando ? 'Enviando…' : c.photoId ? 'Cambiar foto' : 'Foto'}
      </Boton>
      <input
        ref={entrada}
        type="file"
        accept="image/*"
        hidden
        aria-label={`Foto de ${c.drinkName}`}
        onChange={e => {
          const foto = e.target.files?.[0];
          e.target.value = ''; // Para poder repetir con la misma si ha fallado.
          void enviar(foto);
        }}
      />
    </>
  );
}

export function Fotos({ de }: { de: readonly ConsumptionView[] }) {
  const [dialogo, abrir] = useDialogo();
  const con = de.filter(c => c.photoId);
  if (con.length === 0) return null;
  return (
    <div className="fotos">
      {con.map(c => (
        <button key={c.photoId} type="button" className="foto" aria-label={describir(c)} onClick={() => abrir(<Ver c={c} />)}>
          <Imagen key={c.photoId} src={direccion(c, 'miniatura')} />
        </button>
      ))}
      {dialogo}
    </div>
  );
}

function Ver({ c }: { c: ConsumptionView }) {
  const cerrar = useCerrar();
  return (
    <Dialogo titulo={`${c.drinkName}, ${c.formatName.toLowerCase()}`} cerrarTexto="Cerrar">
      <div className="foto-grande">
        <Imagen src={direccion(c, 'vista')} alt={describir(c)} />
      </div>
      {c.isMine && (
        <div className="fila">
          <PonerFoto c={c} alTerminar={cerrar} />
          <Boton
            variante="peligro"
            onClick={async () => {
              await api('DELETE', `/consumiciones/${c.id}/foto`);
              cerrar();
              avisar('Foto quitada.');
            }}
          >
            Quitar
          </Boton>
        </div>
      )}
    </Dialogo>
  );
}

function Imagen({ src, alt = '' }: { src: string; alt?: string }) {
  const [falla, setFalla] = useState(false);
  return falla ? (
    <span className="suave pequeno">La foto no está disponible ahora.</span>
  ) : (
    <img src={src} alt={alt} loading="lazy" decoding="async" onError={() => setFalla(true)} />
  );
}
