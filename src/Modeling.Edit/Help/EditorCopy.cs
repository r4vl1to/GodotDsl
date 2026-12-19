using Modeling.Edit.Shortcuts;

namespace Modeling.Edit.Help;

/// <summary>
/// Plain-Spanish help text, tooltips, legend descriptions, and user-facing messages.
/// Kept in Modeling.Edit (pure C#) so wording and absence of technical jargon can be unit-tested.
/// </summary>
public static class EditorCopy
{
    public const string WelcomeTitle = "Bienvenido al editor visual de modelos";

    public const string WelcomeSubtitle =
        "Aquí diseñas las piezas de tu juego (como Personaje, Objeto o Misión), " +
        "los datos que guarda cada una y cómo se conectan entre sí, sin escribir código a mano.";

    public const string WelcomeHint =
        "Elige cómo empezar. Si es tu primera vez, prueba el ejemplo de Inventario o pulsa el botón «?» arriba para ver una guía rápida.";

    public const string EmptyModelCanvasHint =
        "Tu modelo aún no tiene clases. Pulsa «+ Nueva clase» en la barra superior para crear la primera.";

    // Toolbar tooltips
    public const string TooltipNewModel =
        "Crea un modelo en blanco listo para añadir tus propias clases, datos y enlaces.";

    public const string TooltipOpenModel =
        "Abre un modelo guardado desde tu ordenador (recuerda la última carpeta usada).";

    public const string TooltipAddClass =
        "Añade una clase nueva al diagrama. Después haz clic en la caja para cambiarle el nombre y añadir datos o enlaces.";

    public const string TooltipSave =
        "Guarda tus cambios y la posición actual de las cajas. Antes de sobrescribir, guarda una copia de seguridad automática. Si aparece «*», hay cambios sin guardar.";

    public const string TooltipAutoLayout =
        "Coloca automáticamente todas las cajas ordenadas por niveles para que no se tapen entre sí.";

    public const string TooltipGenerate =
        "Comprueba que el modelo no tenga errores y genera el código directamente aquí. Pasa el ratón o pulsa «Destino…» para ver o cambiar la carpeta de salida.";

    public const string TooltipValidate =
        "Revisa si tu modelo tiene errores o avisos y los lista abajo. Haz clic en cualquiera para ir directamente al elemento.";

    public const string TooltipDestination =
        "Muestra o cambia la carpeta donde se escribirá el código y el tipo de código a generar.";

    public const string TooltipOpenOutputFolder =
        "Abre en el explorador de archivos la carpeta donde se ha generado el código.";

    public const string TooltipHelp =
        "Abre la guía rápida con ejemplos sencillos de qué significa cada elemento del editor.";

    public const string TooltipShortcuts =
        "Abre el panel de atajos de teclado para verlos, cambiarlos o configurar la confirmación al borrar.";

    public static string FormatTooltipWithShortcut(string baseTooltip, ShortcutManager shortcuts, EditorActionId action)
    {
        ArgumentNullException.ThrowIfNull(shortcuts);
        var binding = shortcuts.GetBinding(action);
        return binding is null
            ? baseTooltip
            : $"{baseTooltip} ({binding.ToDisplayString()})";
    }

    // Generate preview message (Stage B -> Stage C bridge)
    public const string GeneratePreviewTitle = "Generar código desde el diagrama";

    public const string GeneratePreviewBody =
        "Al pulsar Generar, el editor hará dos cosas automáticamente:\n\n" +
        "1. Comprobará que tu diagrama no tenga errores (por ejemplo, nombres repetidos o enlaces incompletos).\n" +
        "2. Si todo está correcto, creará o actualizará el código del juego a partir de tus clases, datos y enlaces, respetando tus reglas escritas a mano.\n\n" +
        "Esta función se activará en el siguiente paso (Etapa C). Mientras tanto, ya puedes diseñar y guardar tu modelo aquí.";

    // Legend descriptions (shown on hover)
    public const string LegendInheritanceText = "● Herencia";
    public const string LegendInheritanceTooltip =
        "Línea azul: una clase hereda todos los datos de otra más general (por ejemplo, Equipamiento hereda de Objeto).";

    public const string LegendReferenceText = "● Referencia";
    public const string LegendReferenceTooltip =
        "Línea verde: enlace normal de una clase hacia otra (por ejemplo, un Personaje apunta a su Gremio).";

    public const string LegendContainmentText = "● Contención";
    public const string LegendContainmentTooltip =
        "Línea naranja: relación de pertenencia. Si borras la clase dueña, también se borran los elementos que contiene (por ejemplo, los objetos dentro de una mochila).";

    public const string LegendDerivedText = "● Derivada";
    public const string LegendDerivedTooltip =
        "Línea gris: enlace inverso automático que muestra el otro lado de una conexión ya existente (por ejemplo, los Miembros de un Gremio).";

    public const string LegendMarkerText = "● Marcadora";
    public const string LegendMarkerTooltip =
        "Línea violeta: etiqueta de sí o no que puede ponerse o quitarse a las clases señaladas (por ejemplo, «Ligado a misión» en un Personaje).";

    // Inspector tooltips
    public const string TooltipClassName =
        "Escribe el nombre de esta clase y pulsa Renombrar o Enter para aplicarlo.";

    public const string TooltipClassRename =
        "Cambia el nombre visible de la clase manteniendo sus enlaces. Si tienes reglas escritas a mano que la usen, verás dónde actualizarlas al generar.";

    public const string TooltipClassBase =
        "Elige una clase más general para que esta aproveche todos sus datos sin repetirlos (por ejemplo, Equipamiento hereda de Objeto).";

    public const string TooltipClassAbstract =
        "Márcala si esta clase solo sirve como plantilla base para otras y nunca se crea directamente por sí sola.";

    public const string TooltipClassDelete =
        "Elimina esta clase del diagrama (te pedirá confirmación antes). También quita las conexiones que apuntaban a ella.";

    public const string TooltipAddAttribute =
        "Añade un nuevo dato a esta clase (por ejemplo, Nombre, Nivel o Vida).";

    public const string TooltipAttributeName =
        "Nombre de este dato. Pulsa Renombrar o Enter para aplicar el cambio.";

    public const string TooltipAttributeRename =
        "Cambia el nombre de este dato. Si alguna regla escrita a mano lo usa, verás dónde ajustarla al generar.";

    public const string TooltipAttributeDelete =
        "Elimina este dato de la clase (te pedirá confirmación antes).";

    public const string TooltipAttributeType =
        "Elige qué tipo de valor guarda este dato (texto, número, sí/no o lista de opciones). Cambiar el tipo ajusta el valor inicial.";

    public const string TooltipAttributeNullable =
        "Márcala si este dato puede quedarse vacío (sin valor).";

    public const string TooltipAttributeDefault =
        "Valor inicial que tendrá este dato al crear una ficha nueva.";

    public const string TooltipAttributeDefaultApply =
        "Aplica el valor inicial escrito para este dato.";

    public const string TooltipAddReference =
        "Añade un nuevo enlace desde esta clase hacia otra clase del diagrama.";

    public const string TooltipReferenceName =
        "Nombre de este enlace (por ejemplo, Gremio, Dueño o Mochila). Pulsa Renombrar o Enter para aplicarlo.";

    public const string TooltipReferenceRename =
        "Cambia el nombre de este enlace sin perder la conexión.";

    public const string TooltipReferenceDelete =
        "Elimina este enlace de la clase (te pedirá confirmación antes).";

    public const string TooltipReferenceTarget =
        "Elige a qué clase apunta este enlace.";

    public const string TooltipReferenceCardinality =
        "Define cuántas fichas se pueden enlazar: 1 (siempre una), 0..1 (una o ninguna), 0..* (cero o varias), 1..* (al menos una).";

    public const string TooltipReferenceContainment =
        "Márcala si los elementos enlazados pertenecen a esta clase y deben borrarse automáticamente cuando esta se borre.";

    // Empty-state hints
    public const string InspectorNoSelectionHint =
        "Haz clic en una clase del diagrama para cambiar su nombre, añadirle datos o conectarla con otras clases.";

    public const string InspectorEmptyAttributesHint =
        "Esta clase todavía no tiene datos. Pulsa «+ Atributo» para añadir un dato (por ejemplo, Nombre o Nivel).";

    public const string InspectorEmptyReferencesHint =
        "Esta clase todavía no tiene enlaces. Pulsa «+ Referencia» para conectarla con otra clase.";

    public const string NodeEmptyAttributesHint = "(Sin datos — pulsa + Atributo en el panel derecho)";

    public const string NodeEmptyReferencesHint = "(Sin enlaces — pulsa + Referencia en el panel derecho)";

    // Integrated Help Guide (plain Spanish, zero technical jargon, reflects active shortcuts)
    public const string HelpDialogTitle = "Guía rápida del editor";

    public static string HelpGuideText => BuildHelpGuideText(new ShortcutManager());

    public static string BuildHelpGuideText(ShortcutManager shortcuts)
    {
        ArgumentNullException.ThrowIfNull(shortcuts);

        string kDelete = shortcuts.GetDisplayText(EditorActionId.DeleteSelected);
        string kUndo = shortcuts.GetDisplayText(EditorActionId.Undo);
        string kRedo = shortcuts.GetDisplayText(EditorActionId.Redo);
        string kSave = shortcuts.GetDisplayText(EditorActionId.Save);
        string kNewClass = shortcuts.GetDisplayText(EditorActionId.AddClass);
        string kOpen = shortcuts.GetDisplayText(EditorActionId.OpenModel);
        string kValidate = shortcuts.GetDisplayText(EditorActionId.Validate);
        string kGenerate = shortcuts.GetDisplayText(EditorActionId.Generate);
        string kLayout = shortcuts.GetDisplayText(EditorActionId.AutoLayout);
        string kHelp = shortcuts.GetDisplayText(EditorActionId.OpenHelp);
        string kShortcuts = shortcuts.GetDisplayText(EditorActionId.OpenShortcuts);

        return
            "Cómo funciona este editor (con un mini ejemplo)\n" +
            "Imagina un juego de rol sencillo: tienes un Personaje, varios Objetos en su mochila y un Gremio.\n\n" +
            "• Clase (cada caja del diagrama):\n" +
            "  Es la ficha de un tipo de elemento de tu juego. Por ejemplo: Personaje, Objeto o Misión.\n" +
            $"  Para crear una nueva, pulsa «+ Nueva clase» ({kNewClass}) arriba y luego haz clic en la caja.\n\n" +
            "• Dato / Atributo (las líneas dentro de una caja):\n" +
            "  Es la información que guarda cada ficha. Por ejemplo, Personaje tiene los datos Nombre (texto) y Nivel (número).\n" +
            "  Para añadir uno, selecciona la clase y pulsa «+ Atributo» en el panel derecho.\n\n" +
            "• Enlace / Referencia (flechas verdes o naranjas):\n" +
            "  Conecta una clase con otra. Por ejemplo, un Personaje tiene un enlace «Gremio» (0..1: puede pertenecer a uno o ninguno) y «Mochila» (0..*: puede llevar varios objetos).\n" +
            "  Para añadir uno, selecciona la clase y pulsa «+ Referencia».\n\n" +
            "• Herencia (flecha azul):\n" +
            "  Hace que una clase aproveche todos los datos de otra más general sin repetirlos.\n" +
            "  Ejemplo: Equipamiento hereda de Objeto, así que automáticamente tiene peso y valor, y solo añade sus propios datos (como ataque o defensa).\n\n" +
            "• Contención (flecha naranja):\n" +
            "  Es un enlace que significa «pertenece a». Si borras la clase dueña, también se borran los elementos que contiene.\n" +
            "  Ejemplo: si borras un Personaje, desaparecen los Objetos guardados dentro de su mochila, pero no se borra el Gremio al que pertenecía.\n\n" +
            "• Marcadora (flecha violeta):\n" +
            "  Es una etiqueta de sí o no que se puede poner o quitar a ciertas clases.\n" +
            "  Ejemplo: la etiqueta «Ligado a misión» en un Personaje.\n\n" +
            "• Qué significa «*» y «Guardar»:\n" +
            "  Si ves un asterisco (*) en el botón Guardar o junto al nombre del modelo, significa que tienes cambios sin guardar.\n" +
            $"  Al pulsar «Guardar» ({kSave}), se guardan tu diagrama y la posición de todas las cajas, y además se crea automáticamente una copia de seguridad de la versión anterior.\n\n" +
            "• Qué hace «Generar»:\n" +
            $"  Al pulsar «Generar» ({kGenerate}), revisa si hay errores en tu diseño y crea automáticamente el código del juego en la carpeta elegida, sin borrar tus reglas escritas a mano.\n\n" +
            "• Atajos de teclado vigentes y cómo cambiarlos:\n" +
            $"  - Borrar clase, dato o enlace seleccionado: {kDelete}  (no actúa mientras escribes en un cuadro de texto)\n" +
            $"  - Deshacer / Rehacer: {kUndo}  /  {kRedo}\n" +
            $"  - Guardar / Abrir: {kSave}  /  {kOpen}\n" +
            $"  - Nueva clase / Reorganizar: {kNewClass}  /  {kLayout}\n" +
            $"  - Validar / Generar: {kValidate}  /  {kGenerate}\n" +
            $"  - Guía rápida / Atajos de teclado: {kHelp}  /  {kShortcuts}\n" +
            $"  Para cambiar cualquier atajo, pulsa el botón «Atajos» en la barra superior (o {kShortcuts}), haz clic sobre el atajo que quieras modificar y pulsa la nueva combinación de teclas (o Esc para cancelar). Si la combinación ya está ocupada, podrás elegir entre intercambiarlos, reasignarlo o cancelar. En ese mismo panel puedes activar o desactivar la confirmación al borrar y restaurar los valores por defecto.";
    }

    // Plain-Spanish rename/delete warnings (1-2 sentences, what happens + what to do, no internal paths)
    public static string BuildRenameWarning(string elementLabel, string oldName, string newName) =>
        $"Has renombrado {elementLabel} de '{oldName}' a '{newName}'. " +
        "Si hay reglas escritas a mano que usen el nombre anterior, al generar verás dónde actualizarlas.";

    public static string BuildDeleteWarning(string elementLabel, string elementName) =>
        $"Has borrado {elementLabel} '{elementName}'. " +
        "Si había reglas escritas a mano que dependían de este elemento, al generar verás dónde ajustarlas.";
}
