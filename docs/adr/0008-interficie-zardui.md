# ADR 0008 · Interfície amb ZardUI

Estat acceptat. 5 de desembre de 2026. Concreta el requisit de l'ADR 0001.

## Context

L'usuari requereix refer tota la UI existent perquè la incorporació inicial
només dels botons no satisfà l'stack acordat. Es prioritza aquesta correcció
abans d'ampliar funcionalitats.

## Regles

- ZardUI és la base dels controls i components de presentació de totes les vistes.
  S'incorpora el codi font oficial amb llicència MIT, versió i adaptacions traçables.
  No es creen imitacions locals amb noms de components ZardUI.
- Angular 21 standalone, Signals, Reactive Forms i Tailwind 4 continuen sent
  l'stack. Cada component upstream es comprova en aquest entorn abans d'utilitzar-lo.
- El tema declara els tokens semàntics complets que utilitzen els components.
  Els camps, taules, targetes, botons, selectors i avisos comparteixen el tema.
- Tailwind composa layout, espaiat i responsive. El shell i la navegació es
  construeixen amb aquests components; no s'afegeixen controls interactius
  alternatius quan existeix un component ZardUI adequat.
- `native-select` és el component oficial per als selectors natius actuals.
  Els formularis poden ser en línia. Diàlegs i altres overlays futurs utilitzaran
  els components oficials amb la gestió de focus i les dependències necessàries.
- Els modes de consulta, alta i edició són excloents. Editar no mostra un
  formulari d’alta addicional. Crear exigeix una acció explícita; desar o
  cancel·lar retorna a la consulta o llista, sense obrir una alta buida.
- Les vistes funcionals estan separades: inici, finques, persones, invitacions
  i comunitats. Només s'ofereixen seccions implementades i autoritzades.
- La UI no decideix permisos de negoci. Consumeix capacitats de l'API; el
  servidor manté l'autorització. Canviar de comunitat invalida la secció si
  deixa de ser accessible i no mostra codis privats de la comunitat anterior.
- Es mantenen labels, navegació amb teclat, focus visible, errors i estats
  anunciables, textos extraïbles en català, estats buits i ús mòbil.
- Abans de donar una pantalla per acabada cal build, proves dels fluxos
  afectats i revisió visual en escriptori i mòbil. No n'hi ha prou amb importar
  un botó ni amb verificar només que el build compila.

## Abast i verificació

El canvi cobreix totes les pantalles existents, sense ampliar els mòduls de negoci.
No habilita finances, tiquets, agenda ni portal del propietari encara pendents.
La procedència dels components es documenta a
[ZARDUI.md](../../frontend/src/app/shared/ZARDUI.md). Les evidències de validació
es registren a ROADMAP.md i a la continuïtat del projecte.

## Patró de llistes de gestió

Taules oficials ZardUI amb densitat compacta/estàndard/confort, preferència
persistent i columnes ordenables accessibles. Ordenació global al servidor
amb llista explícita de columnes, estable entre pàgines. Paginació amb mida
10/25/50/100, primera/anterior/següent i detecció real de pàgina següent.
No presentar totals inventats ni ordenar només les files de la pàgina actual.
Els controls de cerca, ordenació, vista i paginació comparteixen composicions.
Les llistes de gestió utilitzen sempre taules, també en mòbil: contenidor
amb desplaçament horitzontal local, accessible amb teclat i amb nom. No
substituir-les per targetes segons l’amplada. Capçalera clara,
acció principal explícita, estats buits/errors i formularis separats de la llista.
Les vistes de gestió es carreguen sota demanda, mantenint el pressupost del shell.

## Pàgina d'inici de la comunitat

Actualització del 16 de desembre de 2026: l'inici ja no mostra targetes
d'accés a les seccions, perquè el menú lateral ja hi porta. Tampoc no mostra
els contactes preferents ni la seguretat del compte. L'inici es limita a la
targeta de la comunitat fins que es decideixi el contingut definitiu.

La verificació en dos passos és una dada del compte, no de la comunitat. Es
gestiona a la secció «Seguretat del compte», al peu del menú lateral, al costat
d'«Accepta una invitació» i «Tanca la sessió». L'activació obligatòria per als
perfils globals continua bloquejant el shell fins que es completa.

L'administració global té un menú, una capçalera i un catàleg propis. La
configuració de la comunitat queda al menú local.

## Capçalera i peu comuns de les taules

Cada llista evita un segon bloc d'overview amb títol/descripció redundants.
La barra superior conserva l'acció principal. El menú de tres punts verticals
se situa a l'extrem dret de l'última cel·la de la capçalera de la taula. Ordenació i densitat es troben dins d'aquest menú; la cerca
queda visible. El peu concentra paginació, mida de pàgina i un botó amb icona
refresh i nom accessible, sense un botó textual de recàrrega a la capçalera.

ListControls compon el Popover oficial ZardUI, amb seleccions natives i focus
gestionat amb Angular CDK. És un diàleg d'opcions, no un menu ARIA amb controls
de formulari incorrectament etiquetats. Escape/tancar retornen focus al botó;
un clic fora tanca el desplegable. La configuració de densitat continua sent
persistent i l'ordenació continua executant-se al servidor. Les llistes de
titularitats i la consulta inversa també mantenen taules en mòbil.

Les accions de les files es representen amb icones Lucide dins de botons
natius ZardUI, amb nom accessible traduïble i title descriptiu. Les accions
primàries d'alta i els formularis conserven text. L'engranatge al costat del
títol de cada secció local obre Configuració de la comunitat activa; només
es mostra amb el permís local existent, fora del catàleg global i de la
mateixa pantalla de configuració. No concedeix permisos nous.
La capçalera i el disparador d'opcions es conserven durant les recàrregues;
la regió de taula exposa aria-busy sense perdre el menú i el focus.


## Càrrega inicial i límits dels mòduls

El shell conserva identitat, selecció de comunitat i navegació. L’adaptador
`AppNavigation` utilitza `Location` d’Angular per llegir els paràmetres de la URL
i seguir l’historial del navegador. La configuració de comunitat, la seguretat
del compte (inclosa l’activació obligatòria del segon factor) i les invitacions
es carreguen quan s’obren. La restauració de sessió acaba abans de carregar
la invitació anònima o el panell de recuperació. Els inputs, outputs, permisos i
enllaços directes mantenen el contracte existent.

La mida es comprova sobre el build de producció i el seu graf d'imports estàtics,
i les peticions del navegador confirmen la càrrega quan s'obre cada vista.
Les adaptacions de compilació del codi oficial es documenten a ZARDUI.md;
no es substitueixen components ni s'augmenta el pressupost per ocultar avisos.
