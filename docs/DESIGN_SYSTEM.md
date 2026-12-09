# Sistema de diseño de La Llama Del Bosque

La interfaz ayuda a registrar, consultar y corregir operaciones con el vocabulario del negocio. Cada pantalla debe indicar dónde está la persona, qué puede hacer y si su trabajo quedó guardado.

## Bases compartidas

| Elemento | Implementación |
| --- | --- |
| Navegación y contenido | `Views/Shared/_Layout.cshtml`, con `app-navbar`, `app-shell`, `app-main` y `app-footer` |
| Tipografía | Outfit para interfaz y encabezados, con respaldo `sans-serif` |
| Marca | `--primary` para acciones principales, `--primary-strong` para énfasis y foco, `--secondary` como acento |
| Superficies | `--background`, `--surface`, `--surface-soft` y `--layout` |
| Texto y bordes | `--text-main`, `--text-muted` y `--border-color` |
| Estados | `--success`, `--warning` y `--danger`, acompañados por texto |
| Forma y profundidad | `--radius-sm`, `--radius-md`, `--radius-lg` y `--shadow-*` |

Los tokens viven en `wwwroot/css/site.css`. Usar Bootstrap y los estilos compartidos antes de crear una clase específica. Las reglas de una pantalla pueden controlar su distribución, ancho y orden visual.

## Componentes y comportamiento

| Componente | Regla de uso |
| --- | --- |
| Encabezado de sección | `ds-section-title` alinea el título y las acciones, incluso cuando se acomodan en varias líneas. |
| Total o indicador | `ds-kpi`, `ds-kpi-label` y `ds-kpi-value`. Indicar en la etiqueta si corresponde al turno o al día. |
| Botones | `btn-primary` para la acción principal, `btn-outline-*` para una acción complementaria, `btn-secondary` para cancelar, `btn-danger` para eliminar y `btn-success` para confirmar una operación puntual. Usar verbos concretos como «Guardar SINPE». |
| Formularios | Etiqueta visible, ayuda breve cuando aporta información y error junto al campo. Asociar la etiqueta con el control y conservar el valor cuando se rechaza un formulario. |
| Tablas y listados | Encabezados claros, importes alineados y acciones compactas. En móvil, agrupar los campos por registro y conservar sus etiquetas. Si una lista necesita desplazamiento horizontal, mantener también accesible el control de acciones. |
| Diálogos | Usar para decidir algo con consecuencias, por ejemplo aplicar un abono. Indicar el resultado de cada opción y permitir cancelar. Al cerrar, devolver el foco al control que abrió el diálogo. |
| Estado de guardado | Usar «Guardando», «Guardado» o «Sin guardar» cerca de la acción. Un guardado por fila protege sus controles durante la solicitud. El éxito debe corresponder a datos persistidos. |
| Iconos y ayuda | Material Icons acompaña la acción. Cuando un icono es el único control, darle un nombre accesible. La ayuda contextual se puede abrir mediante teclado o toque. |
| Navegación por teclado | Mantener orden de foco, indicador visible y acceso a todos los controles. El menú colapsable debe apuntar al mismo ID que anuncia en `aria-controls`. |

## Campo de dinero en colones

Marcar los campos monetarios compatibles con `data-money`. `wwwroot/js/money-fields.js` presenta el valor formateado al perder el foco y mantiene el control numérico original para editar, validar y enviar el importe. Los campos añadidos dinámicamente reciben el mismo comportamiento.

```html
<label for="amount" class="form-label">Monto recibido</label>
<input id="amount" name="amount" type="number" class="form-control"
       data-money inputmode="decimal" min="0" step="0.01">
```

- Escribir `40000` muestra **₡40.000** al salir del campo. Con centavos se ve **₡40.000,50**.
- Vacío y cero representan estados distintos. El campo vacío queda en blanco y cero se muestra como **₡0**.
- Se puede pegar una cifra local, por ejemplo `₡40.000,50`. El formulario envía `40000.50`, sin símbolo ni separador de miles.
- Si se modifica el valor desde JavaScript, disparar el evento `input` para sincronizar el campo y sus totales.
- Para importes de solo lectura, usar `ToCRC()` en Razor o `window.LlamaMoney.format(value)` en JavaScript. Si el dato es opcional, representar la ausencia antes de llamar al formateador.
- El atributo se usa en importes, con las restricciones de cada operación. Las cantidades, identificadores, números de lotería y porcentajes mantienen su propio formato.
- Si un formulario heredado todavía recibe importes como texto, verificar primero cómo los procesa su controlador antes de migrar su entrada al componente.

El componente se usa en los campos numéricos de **Caja, SINPE, tarjeta, proveedores y premios pagados**. Los reportes que ya llaman a `ToCRC()` comparten la presentación en colones.

## Patrones de Caja

- **Registrar un movimiento** muestra la fecha y el turno, los campos de esa operación, una acción de guardado y una lista para confirmar lo registrado.
- **Hoja de Caja** sigue el orden de la libreta. Los campos siguen ese mismo orden en celular. Los totales automáticos llevan etiqueta propia y «Ver detalle» donde se pueda consultar su origen.
- **Importes registrados frente a límites** se distinguen por sus etiquetas. El usuario escribe lo pagado y, cuando corresponde, ve el máximo y el saldo restante. Un aviso de recuento tiene un tratamiento visual distinto a un error que impide aplicar un movimiento.

Estas reglas describen la presentación y la interacción. Cada pantalla define qué guarda, qué calcula y cuándo aplica sus reglas de negocio.

## Inventario revisado

| Pantallas | Patrones que se comparten |
| --- | --- |
| Acceso e Inicio | Formulario de acceso, acciones frecuentes y tarjetas de indicadores. |
| Créditos | Listado de clientes, importes, formularios de movimientos y confirmaciones. |
| Ventas de lotería y Premios | Tablas, acciones por sorteo, filtros, avisos y reportes. |
| Caja, calendarios de Turnos y Colaboradores | Registro rápido, consulta de totales, controles de fecha, estados y catálogo. |
| Inventario, Familias, Departamentos y Proveedores | Tablas, formularios de catálogo y confirmaciones de eliminación. |

Al verificar cambios, revisar al menos una pantalla en escritorio y celular, la navegación por teclado, un estado vacío, un error y una operación guardada. En campos monetarios comprobar además cero, centavos, pegado y el valor que llega al servidor.
