import { Dialogo } from '@ofm24/ui';

export const Confirmar = ({
  titulo,
  texto,
  boton,
  peligro = true,
  enviar
}: {
  titulo: string;
  texto: string;
  boton: string;
  peligro?: boolean;
  enviar: () => unknown;
}) => (
  <Dialogo titulo={titulo} boton={boton} peligro={peligro} enviar={enviar}>
    <p>{texto}</p>
  </Dialogo>
);
