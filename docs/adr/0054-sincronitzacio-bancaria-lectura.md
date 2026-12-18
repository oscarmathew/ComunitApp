# ADR 0054 · Proposta de sincronització bancària de lectura

Estat proposat. El responsable ha identificat Reconciliation de BBVA com a candidat. La documentació tècnica i les condicions comercials encara s’han de validar.

## Evidència del proveïdor

Font consultada durant aquesta sessió de desenvolupament, [BBVA API Market · Reconciliation](https://www.bbvaapimarket.com/es/banking-apis/es-reconciliation-conciliacion-bancaria/).

La fitxa pública identifica el producte com a privat per a Espanya. Anuncia consulta de saldos, moviments i detall ampliat dels comptes BBVA, i disponibilitat 24/7. Remet a contacte comercial. No s’hi ha trobat un contracte d’endpoints, esquema d’autenticació, preus, retenció històrica ni condicions d’accés per a una comunitat o per a un servei que treballa amb comunitats de tercers. La promesa comercial de consultes sense límit requereix contrastar quotes i condicions operatives.

No s’han creat comptes, enviat sol·licituds ni connectat dades bancàries.

## Encaix proposat

El banc aporta evidències de saldo i moviments. Application normalitza i valida la lectura, conserva l’origen i la posa a disposició de la revisió. La conciliació i els efectes econòmics continuen regits pels casos d’ús existents.

Un port de lectura independent del proveïdor hauria de retornar compte extern, pàgina de moviments, cursor, dates bancàries, import exacte, moneda, identificador estable i estat comptabilitzat o provisional si el contracte els ofereix. Conservar instant d’obtenció i origen. Un adaptador BBVA implementaria el port. Altres adaptadors o un agregador multibanc permetrien ampliar la cobertura. CSV i XLSX continuen disponibles.

Cada connexió s’associa explícitament a una comunitat i als comptes de tresoreria autoritzats. La revocació es comprova també en sincronitzacions programades. Les credencials i el protocol d’accés s’implementaran segons el contracte tècnic validat.

## Increment inicial proposat

1. Obtenir contracte tècnic, requisits d’accés, cost i sandbox.
2. Provar un adaptador simulat amb moviments ficticis i permisos entre dues comunitats.
3. Provar paginació, reintents, cursor, errors parcials i revocació. Identificar cada moviment amb origen, connexió, compte extern i identificador bancari estable.
4. Distingir moviments provisionals i comptabilitzats. No inventar un identificador estable amb data, concepte i import, ja que dues operacions legítimes poden coincidir.
5. Preveure el solapament amb fitxers importats. Proposar coincidències per revisar i conservar les evidències. Una sincronització no ha de duplicar un cobrament o eliminar moviments legítims.
6. Mostrar per separat saldo observat al banc, moment d’observació, període realment consultat i saldo confirmat manualment. No substituir ni reescriure tancaments existents.

El primer connector serà de lectura. La consulta de moviments no confirma la presentació d’una remesa, la doble signatura ni l’autorització d’un pagament.

## Informació pendent de BBVA

- Admissió del compte de la comunitat i del model d’accés de ComunitAPP.
- Preu, alta, sandbox i possibles certificats o altres requisits.
- Autenticació, consentiment, abast per compte i revocació.
- Històric disponible, paginació, quotes, incidències i garanties de disponibilitat.
- Estabilitat dels IDs, estat pendent/comptabilitzat, correccions i anul·lacions.
- Referències de remeses, EndToEndId, devolucions, comissions i agrupacions.
- Naturalesa del saldo, data de valor, tall, moneda i zona horària.

No s’utilitzarà aquesta fitxa comercial com a justificació per donar per confirmats els terminis de presentació SEPA.
