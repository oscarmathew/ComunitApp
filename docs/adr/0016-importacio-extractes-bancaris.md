# ADR 0016 · Importació assistida d'extractes bancaris

Estat: requisit de producte acceptat; implementació pendent a la fase 2.
8 de desembre de 2026.

## Requisit confirmat

L'usuari demana importar l'extracte mensual del banc, identificar despeses
candidates i detectar les que ja estan registrades. Importar només genera
propostes per revisar: no crea despeses ni les modifica automàticament.
Cada incorporació o vinculació requereix una confirmació explícita.

El període mensual és un ús habitual, no una restricció del model. Cal poder
revisar també extractes solapats i reimportacions sense duplicar operacions.
No es tracta d'una connexió directa al banc ni requereix IA o serveis externs.

## Abast i dependències

Actualment existeix el catàleg de categories (ADR 0014); encara no existeixen
el registre d'Expense, els comptes ni els moviments bancaris. Per tant, aquest
ADR defineix el flux i els criteris exigibles abans d'habilitar-lo. No presenta
la importació ni la detecció contra despeses reals com a implementades.

L'ordre d'implementació és: registre de despeses i comptes autoritzats;
lectura i previsualització d'extractes; propostes/coincidències contra dades
persistides; confirmació idempotent i auditoria. La conciliació i les regles
sobre pagaments parcials o agrupats es defineixen abans d'habilitar-les.
No s'assumeix que una fila bancària equivalgui a una única despesa.

## Formats i normalització

Primera iteració proposada: CSV, habitual en exportacions bancàries i generable
des d'Excel. L'adaptador XLSX queda previst després, amb la mateixa sortida
normalitzada, sense canviar els casos d'ús. No es promet suport a XLS antic,
macros ni qualsevol plantilla bancària sense validar-la.

L'usuari selecciona comunitat/compte/període i revisa la correspondència de
columnes. Mínims: data, concepte, import i moneda del compte; data valor i
identificador bancari són opcionals. Moneda del compte visible i confirmada
si el fitxer no en porta. Data d'operació i data valor no es confonen.

La previsualització mostra el format de dates, separador, decimals i signe;
no s'endevinen silenciosament valors ambigus com 01/02 o 1,234. Cal suportar
camps entre cometes i conceptes amb separadors/salts de línia. Els perfils de
columnes reutilitzables són configuració, no regles globals d'un banc concret.

Imports amb decimal exacte, dates civils amb DateOnly i política de moneda
explícita. No usar float/double ni arrodonir per fer que una fila sigui vàlida.
La precisió admesa es valida segons el contracte del compte/despesa abans de
confirmar. Es conserven origen, fila i text necessari per explicar la proposta.

## Flux de revisió

1. Carregar i validar el fitxer; comprovar compte i comunitat al servidor.
2. Confirmar la correspondència de columnes i revisar errors per fila.
3. Mostrar una taula ZardUI amb dades normalitzades, errors, possibles
   coincidències i motiu de cada suggeriment.
4. Permetre triar explícitament Crear despesa, Vincular a una existent,
   Ignorar o Deixar pendent. Una coincidència té accés al detall de la despesa.
5. Revisar la selecció i confirmar les accions elegibles. Mostrar el resultat
   per fila i conservar la traçabilitat del lot.

Les sortides de diners són candidates: poden ser transferències, comissions,
reintegraments o altres moviments. El signe no decideix per si sol la naturalesa
comptable. Les entrades/devolucions es distingeixen i no es converteixen en
una despesa positiva per defecte. Les categories suggerides també són propostes;
no s'inventen factures, proveïdors ni regles a partir del concepte bancari.

Crear despesa i reconèixer un pagament són operacions diferents. Carregar el
fitxer, detectar una coincidència o seleccionar una fila no marca res com a
pagat ni altera saldos, rebuts o repartiments. La futura conciliació exigeix
el seu criteri i una acció explícita; no s'incorpora de manera implícita aquí.

## Coincidències i duplicats

Cal distingir tres situacions a la UI:

- **Ja importat**: el mateix moviment ja es troba en un lot anterior del
  mateix compte/comunitat; indicar-ne l'origen i el resultat de revisió.
- **Despesa ja registrada**: existeix un vincle confirmat, o hi ha una candidata
  registrada manualment. En el segon cas mostrar Possible coincidència fins
  que l'usuari la confirmi; proposar vincular, sense crear una segona despesa.
- **Possible duplicat**: similitud amb una altra fila/moviment/despesa, amb
  criteris visibles i resolució manual. No eliminar ni saltar-la silenciosament.

Un identificador bancari només és una clau forta si el perfil del banc garanteix
que identifica el moviment; una referència de remesa/concepte pot repetir-se.
Les claus es limiten sempre a comunitat, compte i font. SHA-256 del fitxer
identifica reimportacions del mateix fitxer, però no resol extractes solapats
ni el mateix extracte exportat en un altre format.

Data, import exacte, moneda, referències i concepte poden generar candidats.
Una empremta derivada d'aquests camps és una pista, no una restricció única
que impedeixi dos càrrecs legítims idèntics. No fer unions automàtiques per
similitud ni tractar una despesa candidata com a conciliada.

La confirmació torna a llegir permisos, versions i vincles al servidor. Claus
d'idempotència i restriccions transaccionals impedeixen crear dues vegades
una despesa des de la mateixa proposta, incloent-hi doble clic o reintent.
La coincidència entre lots diferents també es revisa abans de confirmar.

## Arquitectura i protecció de dades

- Infrastructure implementarà adaptadors de lectura per CSV/XLSX darrere
  d'un port explícit d'Application. Un parser no escriu despeses ni fa conciliació.
- Domain defineix invariants, imports exactes i estats. Application orquestra
  previsualització, candidates i confirmació amb ports de lectura/escriptura,
  identitat, TimeProvider i transaccions. Api adapta fitxers/DTO/ProblemDetails.
- No introduir ara biblioteques de fulls de càlcul ni abstraccions buides. En
  implementar XLSX cal verificar compatibilitat, llicència i límits de lectura.
- Els permisos segueixen l'administració local ja aprovada; cap accés implícit
  per a administració global o altres comunitats. Autoritzar càrrega, lectures,
  descàrregues, confirmació i futurs processos en segon pla. CSRF en escriptures.
- Validar tipus real, mida i nombre de files; processament limitat/streaming
  quan sigui possible. XLSX: límits també de descompressió i cel·les; no executar
  macros, fórmules ni vincles externs. No exposar fórmules si després s'exporta CSV.
- Fitxers i files importades són dades bancàries privades, no fixtures ni logs.
  No incloure IBAN/conceptes sensibles en URLs, telemetria o Git. Definir retenció
  i eliminar l'original quan deixi de ser necessari, preservant l'auditoria mínima.
- Confirmació amb actor/instant del servidor, lot/fila/origen i vincle resultant.
  Crear despesa, establir el vincle i auditar formen una operació atòmica quan
  s'habiliti aquesta acció. Els registres financers consolidats no s'esborren
  per tornar a importar; s'apliquen les rectificacions previstes pel domini.

## Criteris de verificació abans d'habilitar

Parsers amb fitxers ficticis: cometes, separadors, BOM, dates/decimals ambigus,
signes i columnes de càrrec/abonament, errors per fila i precisió. Cap escriptura
com a efecte de previsualitzar o cercar coincidències.

Casos d'ús: despesa prèvia introduïda manualment, vincle ja confirmat, mateixa
fila dues vegades, mateix fitxer, períodes solapats, fitxers diferents amb el
mateix moviment i dos càrrecs legítims idèntics. Les propostes expliquen el motiu
i només la selecció confirmada crea o vincula.

PostgreSQL real: aïllament entre comptes/comunitats, revocació abans de confirmar,
versions, reintents concurrents, idempotència, claus compostes i rollback si falla
l'auditoria. HTTP: autorització, CSRF, límits i fitxers invàlids. UI: previsualitzar,
corregir correspondències, veure la despesa candidata, ignorar/deixar pendent,
confirmar i recuperar l'estat del lot en mòbil/escriptori.
