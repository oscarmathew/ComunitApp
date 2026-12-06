# Components ZardUI

Font oficial: https://github.com/zard-ui/zardui
Versió de referència: `v1.9.0`, commit `dee818d853f97e44fe11120e1067668935c453b7`.
Llicència: [MIT](LICENSE.zardui).

Components incorporats com a codi font, segons el model de distribució de ZardUI:
button, card, field, input, input-group (dependència d'input i textarea),
native-select, textarea, table, alert, badge i separator. També s'incorporen
string-template-outlet i noop, dependències oficials.

Adaptacions locals: imports relatius a l'estructura del projecte; l'import
barrel `shared/core` de card apunta directament a string-template-outlet per
no incorporar proveïdors i dependències que la pantalla no utilitza.
Les variants i el comportament dels components provenen del codi oficial.

Els components seleccionats s'han compilat i provat en Angular 21 i Tailwind 4.
El repositori upstream de referència utilitza Angular 22; això no implica una
actualització de l'stack de ComunitAPP ni compatibilitat de tots els components
upstream amb Angular 21. Cada incorporació futura ha de comprovar els imports,
les API d'Angular i les dependències necessàries abans de copiar-la.

`styles.css` declara els tokens semàntics del tema neutral oficial: background,
foreground, card, primary, secondary, muted, accent, destructive, border,
input, ring i sidebar, i els radis. La tipografia és la pila de sistema.
No s'activa un tema fosc fins que existeixi el flux de preferències corresponent.

`frontend/components.json` configura els directoris i àlies per a futures incorporacions;
la procedència fixada aquí té prioritat sobre una descàrrega no revisada de latest.

`ui-imports.ts` agrupa els components standalone per a les vistes actuals.
Les pantalles de producte componen aquests components amb Tailwind per al layout.
Un formulari en línia no necessita un diàleg. Si s'incorpora un modal, menú emergent
o selector no natiu, cal incorporar el component oficial i les seves dependències,
incloent CDK quan pertoqui, sense implementar un substitut amb el mateix selector.

Validació: build de producció, proves Angular dels fluxos i permisos, extracció
i18n i recorregut en Chromium en escriptori i mòbil. Una classe o selector `z-*`
per si sol no demostra una integració completa; també es revisa la pantalla renderitzada.

## Taules i paginació · revisió del 6 de desembre de 2026

Table i pagination s'han recuperat del repositori oficial, tag v1.9.0,
commit indicat a l'inici d'aquest document. Pagination conserva els seus
components i variants oficials, amb imports relatius. La composició usa
zContent per mostrar Primera/Anterior/Pàgina/Següent sense inventar un total.
La variant compact de table redueix localment el padding vertical a py-1
i l'alçada de capçalera a h-8, per diferenciar-la d'estàndard i confort.

ListControls i TablePager són composicions de producte, amb selectors app-*,
sobre native-select, button i pagination oficials. La densitat i mida de
pàgina són preferències persistents de UiPreferencesStore. Ordenació i
paginació són remotes: columnes permeses al servidor, desempat estable per ID,
50 files inicials i opcions 10/25/50/100. L'API optativa window=true consulta
una fila addicional per determinar HasNext; no presenta totals o última
pàgina desconeguts. La resposta anterior de llista es manté per compatibilitat.

Els headers ordenables exposen aria-sort. El mateix ordre es pot triar en
mòbil. Persones i Finques mantenen les taules en totes les amplades, amb
scroll horitzontal dins d’una regió amb nom i accessible amb teclat. Les
titularitats conserven la seva composició mòbil actual. No s'ordena
només la pàgina carregada. Els controls comparteixen espaiat i jerarquia,
les accions de creació són explícites i els formularis continuen separats.
