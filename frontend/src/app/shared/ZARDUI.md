# Components ZardUI

Font oficial: https://github.com/zard-ui/zardui
Versió de referència: `v1.9.0`, commit `dee818d853f97e44fe11120e1067668935c453b7`.
Llicència: [MIT](LICENSE.zardui).

Components incorporats com a codi font, segons el model de distribució de ZardUI:
button, card, field, input, input-group (dependència d'input i textarea),
native-select, textarea, table, alert, badge, separator, pagination i popover. També s'incorporen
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
mòbil. Les llistes mantenen les taules en totes les amplades, amb
scroll horitzontal dins d’una regió amb nom i accessible amb teclat. No s'ordena
només la pàgina carregada. Els controls comparteixen espaiat i jerarquia,
les accions de creació són explícites i els formularis continuen separats.

## Menú d'opcions de taula

Popover i core/directives/id.directive.ts s'incorporen de la mateixa font
oficial v1.9.0. Imports relatius; core apunta explícitament a id.directive.
Adaptació de compatibilitat: el listener upstream `click.stop`, que requereix
un EventManagerPlugin propi, utilitza `click` natiu amb stopPropagation explícit.
Es conserva el mateix comportament sense introduir un plugin global d'esdeveniments.

Dependència nova @angular/cdk 21.2.14, compatible amb Angular 21 segons els seus
peerDependencies. S'incorporen els estils oficials overlay-prebuilt.css per als
overlays. A11yModule gestiona la captura i el retorn de focus dins del Popover.
No s'ha actualitzat Angular ni s'han creat selectors ZardUI alternatius.

ListControls és el botó de tres punts verticals de l'extrem dret de l'última
cel·la de la capçalera de cada taula.
El Popover conté ordre i densitat, i admet accions secundàries opcionals.
TablePager mostra la icona refresh al peu, amb nom accessible i un output
per recarregar la llista o l'historial corresponent. No es duplica un paginador
dins de cada fila o registre.

Les accions de fila componen botons oficials ZardUI amb icones Lucide via
NgIcon (18 px), aria-label i title. El disparador d'opcions i l'engranatge
de configuració utilitzen 20 px. Els controls d'alta i els formularis
conserven les etiquetes visibles. El shortcut de configuració de la shell
respecta el permís local canInvite; no apareix al context global.

La fila de Finques només mostra la icona Eye (Visualitza). La fitxa és una
composició de Card oficials amb dades generals, coeficient en consulta i
llista limitada de titularitats. La configuració de valors es concentra a
Configuració de comunitat → Gestió de coeficients. Els botons de retorn i
les seccions utilitzen Angular Router/Location segons ADR 0015.

## Checkbox i espai de despeses

Checkbox (component, variants i index) prové del mateix tag v1.9.0 i commit
MIT fixats a l'inici; imports relatius a id.directive, merge-classes i noop.
API d'Angular utilitzada compatible amb 21, NgIcons/lucide ja disponibles;
no hi ha dependències noves. CVA oficial amb Reactive Forms, identificador
associat al label, estat disabled i focus. Validat compilant i amb clic/toc.

ExpenseWorkspace compon formularis i taules amb els components oficials;
no hi ha checkbox natiu alternatiu. ListControls admet ocultar l'ordenació
quan no és aplicable (files CSV en ordre d'origen), conservant la densitat.
Categories continua essent el component existent, ara amb vistes category-*.

### Perfils d'importació CSV

StatementImportProfiles compon Field/Input/NativeSelect/Button oficials ja
integrats, sense nous components ni dependències. Selector amb cerca i pàgines,
accions explícites i missatge role=status. El host és block per respectar
l'espaiat del formulari pare. Revisió visual en 390 i 1440 px, sense desbordament.

### Importació Excel

La vista d'importació reutilitza Input, Field, NativeSelect, Alert i Button
oficials existents per al fitxer CSV/XLSX i la selecció de full. No s'incorporen
controls o paquets nous. Tria obligatòria, estat de lectura accessible, errors
per fila i confirmació EUR. Vistes renderitzades a 390/1440 px, sense
desbordament de pàgina; la taula conserva el desplaçament horitzontal local.

### Resum i exportació de despeses

ExpenseReport reutilitza Field/Input/Button/Alert/Card/Table oficials i els
controls compartits de llista/paginació. No s'afegeixen components ni paquets.
Taula també en mòbil, menú al darrer th, refresh al peu i icones Eye/Download
amb nom accessible. Formulari de filtres separat de les altes i errors de
període accessibles. Vista amb defer, conservada en memòria durant el detall.

### Usuaris i invitacions vinculades

CommunityUsers compon Table/Card/Field/Input/Textarea/NativeSelect/Button/Badge
amb ListControls/Pagination oficials existents. Modes llista/detall/invitació/
historial excloents. Accions Eye/History amb nom accessible, opcions al darrer
th i refresh al peu. L'acceptació de codi és una vista separada; no hi ha alta
per correu sense persona. Cap component o dependència nous.

Gestió global d’administradors de comunitat: `CommunityAdministrators` reutilitza
els components oficials card, table, button, field, input, textarea, native-select
i alert. Taula amb cerca/paginació/densitat, menú al darrer th i refresh al peu;
editor separat amb motiu i versió. Icones Lucide accessibles. Integració al
catàleg global, sense crear un menú de rols dins d’una comunitat.


Càrrecs de junta: CommunityBoard reutilitza card, table, button, field, input,
textarea, alert i badge oficials. Vistes separades d’alta/nom de càrrec,
selecció paginada de persona, preparació, vigent i historial. Taules a totes
les amplades, menú al darrer th, refresh al peu, densitat i paginació. Icones
Lucide amb nom accessible. Dates civils amb CivilDatePipe, audit UTC amb zona
comunitària. No s’introdueixen dependències ni components alternatius.

Revisió de Veïns/arxiu del 9 de desembre: filtres d’arxiu amb Checkbox oficial
existent, opcions del selector amb Button oficial i manteniment de Table/Pager.
La cerca en viu conserva accents al nom mostrat i consulta pàgines remotes,
sense descarregar el catàleg complet. L’accés digital es presenta com a subvista
de Veïns; historial accessible amb rutes de subpanell, sense codis a URL.


Regles de repartiment (10 de desembre): AllocationRules reutilitza Card, Field,
Input, Textarea, NativeSelect, Checkbox, Button, Alert, Badge i Table oficials
ja incorporats. Checkbox usa el ControlValueAccessor oficial amb Reactive Forms.
ListControls al darrer th i TablePager al peu aporten densitat, ordenació remota,
paginació i refresh. Accions Calculator/Pencil/History amb nom accessible.
Modes separats, subpanells a l'historial del navegador i respostes tardanes
invalidades en canviar de comunitat o destruir la vista. Sense dependències noves.


## Càrrega inicial · 11 de desembre de 2026

El shell difereix Invitations i CommunitySettings; l'editor CommunityForm es
carrega quan s'obre. CommunitySettings agrupa les vistes existents de configuració
amb inputs/outputs, i el shell conserva la sessió, la comunitat i la navegació.
La invitació anònima espera que acabi la restauració de sessió per evitar
carregar-la quan el compte ja està autenticat.

Adaptació de compilació als fitxers de variants de card, alert, field i
input-group: anotacions `/* @__PURE__ */` a les factories `cva` de dades
estàtiques, i a les composicions literals `mergeClasses` d'input-group. Permeten
eliminar les definicions no referenciades del paquet; es conserven les classes,
variants i comportament oficials. No aplicar aquesta anotació a operacions amb
efectes observables ni copiar-la automàticament a futures factories diferents.

Verificats els formularis, invitacions, desat/cancel·lació, rutes i retorn enrere,
amb captures a 1440/390 px i inspecció de les peticions dels chunks de producció.
No s'han afegit dependències ni s'ha modificat el pressupost de mida d'Angular.

## Pestanyes d’Economia

Tabs prové de ZardUI v1.9.0 (MIT), amb imports locals. Economia manté la
selecció a l’URL. Les adaptacions incorporen un índex controlat, un nom
accessible al tablist i un mode de contingut extern per vincular les pestanyes
a la vista real sense recrear-la en cada canvi. Les regles de repartiment són
una pestanya més («Regles») en lloc d’un engranatge, per no confondre-les amb la
configuració de la comunitat. Es conserva la navegació amb teclat.

Totes les pestanyes utilitzen la variant `line` de ZardUI per defecte.
El subratllat identifica la selecció tant a la navegació principal com a les
pestanyes secundàries de Despeses i Banc. Cada grup té un nom accessible i
un panell propi. En pantalles estretes el desplaçament horitzontal queda
dins de cada grup.

## Assistent de pressupost

El diàleg de formulari admet una amplada opcional de 42 rem en escriptori
per mostrar les categories disponibles i les seleccionades en dues columnes.
Al mòbil es manté el full inferior. La selecció utilitza botons ZardUI i
Angular CDK Drag & Drop. Sempre es pot completar amb un toc o amb el teclat.

## Assistent d’alta de comunitat

L’assistent (`community-setup`) és una composició de components ZardUI ja
presents: button, card, badge, alert, field i native-select. No s’hi ha copiat
cap component nou ni s’hi ha afegit cap dependència.

- Capçalera fixa amb el nom de la comunitat, accions projectades i una barra
  de progrés amb `role="progressbar"`.
- En escriptori, una llista vertical de passos feta amb botons `ghost` o
  `secondary` i `aria-current="step"`.
- Al mòbil, un `z-native-select` amb el text «Pas X de N».
- Cada pas incrusta el mòdul existent dins d’un `@defer`. El component
  proporciona `AppNavigation` nul perquè els mòduls funcionin en mode autònom
  i no modifiquin l’URL del shell.
- El peu fix conté «Enrere» i «Continua» (o «Ajorna i continua» en un pas
  opcional pendent).
- El pas de comptes (`setup-bank-accounts`) és una vista compacta sobre la
  mateixa API d’Economia.

Pendent: verificar captures a 1440/390 px amb dades de prova.

## Cerca de titulars

El diàleg «Afegeix un titular» utilitza `z-input` amb el patró combobox de
WAI-ARIA, sense copiar cap component nou. La llista de coincidències apareix
sota el camp només mentre s’escriu (cerca al servidor amb 200 ms d’espera i
10 resultats com a màxim). Les opcions són botons `ghost` fora de l’ordre de
tabulació; les fletxes, Retorn i Escapada funcionen des del camp. En triar una
persona, es mostra com a titular seleccionat amb el botó «Canvia» i es pot desar.
Ja no hi ha paginació de persones dins del diàleg.

## Indicadors de l’exercici

La targeta d’Economia → Resum utilitza `z-card`, `z-table`, `z-badge` i
`z-alert`, sense components nous. L’estat del saldo bancari és una insígnia:
`secondary` (Quadra), `destructive` (Diferència) o `outline` (No es pot
comprovar). La taula té un mínim de 48rem i, al mòbil, es desplaça dins d’una
regió amb etiqueta i focus de teclat. Es reutilitza el full d’estils del tauler.
S’ha comprovat el renderitzat a 1366 px i 390 px amb dades fictícies: sense
desbordament fora de la targeta.

Els recomptes diferents de zero són `z-button` de tipus `link` amb etiqueta
accessible. Obren `app-form-modal` (Dialog a l’escriptori i Sheet inferior al
mòbil) amb el detall paginat de les files i un botó `outline` per obrir cada
moviment. Les etiquetes d’error de fila es comparteixen amb la revisió d’extractes
a `shared/statement-row-errors.ts`.
