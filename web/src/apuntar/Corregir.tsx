import { Boton, Campo, Contador, Dialogo, avisar, useCerrar } from '@ofm24/ui';
import { useState } from 'react';
import type { ConsumptionView, CorrectionData } from '../api.gen';
import { api } from '../servidor';
import { deCampo, escrito, leerNumero, obligatorio, paraCampo, texto } from '../textos';
import { ElegirLocal } from './ElegirLocal';
import type { Lugar } from './optimista';

export function Corregir({ consumicion: c }: { consumicion: ConsumptionView }) {
  const [lugar, setLugar] = useState<Lugar | null>(c.venueId ? { id: c.venueId, name: c.venueName ?? 'Local' } : null);
  const cerrar = useCerrar();
  const antes = paraCampo(new Date(c.consumedAt));
  const guardar = async (datos: FormData) => {
    const cuando = texto(datos, 'cuando');
    await api('PUT', `/consumiciones/${c.id}`, {
      quantity: c.roundId ? c.quantity : obligatorio(leerNumero(texto(datos, 'cantidad'), 'La cantidad'), 'la cantidad'),
      price: leerNumero(texto(datos, 'precio'), 'El precio'),
      venueId: lugar?.id ?? null,
      at: cuando === antes ? c.consumedAt : deCampo(cuando) // El campo no tiene segundos: sin tocarlo, se queda la hora exacta.
    } satisfies CorrectionData);
    avisar('Corregida.');
  };
  return (
    <Dialogo titulo={`${c.drinkName}, ${c.formatName.toLowerCase()}`} boton="Guardar" enviar={guardar}>
      <ElegirLocal valor={lugar} alElegir={setLugar} />
      {!c.roundId && (
        <Campo texto="Cantidad">
          <Contador nombre="Cantidad" name="cantidad" paso={1} minimo={1} defaultValue={c.quantity} inputMode="numeric" />
        </Campo>
      )}
      <div className="campos anchos">
        <Campo texto="Precio por unidad, en €">
          <input name="precio" inputMode="decimal" autoComplete="off" defaultValue={escrito(c.price)} />
        </Campo>
        <Campo texto="Cuándo">
          <input type="datetime-local" name="cuando" required max={paraCampo(new Date())} defaultValue={antes} />
        </Campo>
      </div>
      <div>
        <Boton
          variante="peligro"
          onClick={async () => {
            await api('DELETE', `/consumiciones/${c.id}`);
            cerrar();
            avisar('Borrada.');
          }}
        >
          {c.roundId ? 'No me la tomé' : 'Borrar'}
        </Boton>
      </div>
    </Dialogo>
  );
}
