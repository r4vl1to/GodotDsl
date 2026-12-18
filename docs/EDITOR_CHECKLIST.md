# Lista de comprobación del editor visual (autoexplicativo)

> **Criterio de aceptación principal:** una persona que no conoce el proyecto ni sabe programar debe poder **crear una clase nueva con un dato y un enlace, guardar y reabrir**, guiándose **únicamente por lo que aparece en pantalla** (sin consultar documentación externa ni editar archivos a mano).

---

## 1. Primera pantalla (sin modelo abierto)

- [ ] Al abrir el editor, **no** aparece un lienzo vacío: se muestra una tarjeta de bienvenida con una explicación breve y tres botones claros:
  - **«Nuevo modelo»**
  - **«Abrir modelo»**
  - **«Abrir el ejemplo (Inventario)»**
- [ ] Al pasar el ratón por encima de cada botón aparece un texto de ayuda explicando qué hace.

## 2. Guía rápida integrada (`?`) y leyenda de colores

- [ ] Al pulsar el botón **`?`** en la barra superior, se abre una guía en español sencillo con un mini ejemplo.
- [ ] La guía explica claramente qué es: **Clase**, **Dato/Atributo**, **Enlace/Referencia**, **Herencia**, **Contención**, **Marcadora**, qué significa **`*`** y **`Guardar`**, y qué hace **`Generar`** — sin términos técnicos de programación.
- [ ] Al pasar el ratón por cada color de la leyenda (`● Herencia`, `● Referencia`, `● Contención`, `● Derivada`, `● Marcadora`), aparece un tooltip que explica qué representa esa línea con un ejemplo.

## 3. Prueba principal (guiándote solo por la pantalla)

- [ ] Pulsa **«Nuevo modelo»** en la bienvenida: el lienzo indica claramente qué hacer a continuación (*«Pulsa + Nueva clase…»*).
- [ ] Pulsa **«+ Nueva clase»** dos veces (por ejemplo, para crear `Heroe` y `Objeto`):
  - [ ] Mientras una clase no tiene datos ni enlaces, muestra pistas visibles tanto en la propia caja como en el panel derecho (*«Pulsa + Atributo…»* y *«Pulsa + Referencia…»*).
- [ ] Haz clic en la primera caja y usa el panel derecho para:
  - [ ] **Renombrarla** (comprobando el tooltip del botón y el aviso claro en la barra inferior).
  - [ ] **Añadir un dato** con **«+ Atributo»**, cambiarle el nombre, elegir tipo (con etiquetas claras como *Texto*, *Número entero*, *Sí / No*) y revisar el tooltip de *Opcional* y *Valor inicial*.
  - [ ] **Añadir un enlace** con **«+ Referencia»**, apuntarlo a la segunda clase, elegir cantidad (con etiquetas claras como *0..1 (opcional)* o *0..* (varios)*) y comprobar el tooltip de *Contención*.
- [ ] Mueve las cajas a una posición que te guste y observa que aparece el asterisco **`*`** en **«Guardar *»**.
- [ ] Pulsa **«Guardar *»**, elige un nombre y carpeta (por ejemplo en `/tmp/mi_prueba`), guarda y comprueba que el asterisco **`*`** desaparece.
- [ ] Cierra el editor, vuelve a abrirlo, pulsa **«Abrir modelo»**:
  - [ ] El diálogo empieza automáticamente en la **última carpeta usada**.
  - [ ] Al abrir el archivo guardado, reaparecen tus clases, el dato, el enlace y la **posición exacta de cada caja**.

## 4. Ejemplo de Inventario, borrado seguro y botón «Generar»

- [ ] Desde la bienvenida (o con **«Abrir el ejemplo (Inventario)»**), abre el ejemplo y comprueba que al seleccionar una clase se resaltan sus conexiones y se atenúan las demás.
- [ ] Prueba a pulsar **Borrar** en un dato, enlace o clase (sobre una copia temporal):
  - [ ] Pide **confirmación** antes de borrar con un mensaje en 1–2 frases en lenguaje llano que explica qué ocurre y qué hacer al generar (sin rutas internas innecesarias).
  - [ ] Al pulsar **Cancelar**, no se borra nada.
- [ ] Pasa el ratón por el botón **«Generar»** y púlsalo: explica con claridad qué hará (comprobar errores y generar código sin tocar tus reglas escritas a mano) antes de que se active en la Etapa C.
