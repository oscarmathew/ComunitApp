# ADR 0025 · Regles de repartiment

Estat acceptat. 10 de desembre de 2026.

## Decisió i abast

Cada comunitat pot definir regles de repartiment amb nom, mètode i participants
explícits. Els mètodes són Coefficient i Equal. Una regla pot vincular-se
opcionalment a una categoria de despesa (ADR 0014). Ser un local no implica cap
exempció automàtica: l'exempció és no incloure la finca com a participant.

Aquest increment defineix les regles i una previsualització de càlcul. No crea
obligacions, quotes, rebuts ni moviments econòmics.

## Historial, permisos i concurrència

AllocationRule conserva la capçalera (nom normalitzat únic per comunitat i versió).
Cada alta o canvi afegeix una AllocationRuleRevision immutable amb versió
consecutiva, nom, mètode, categoria, motiu, actor i instant UTC EffectiveFrom, i
la seva llista de participants. No hi ha edició ni eliminació de revisions.
Només administradors (locals o globals segons ADR 0024). La inserció comprova
permís i versió esperada a la mateixa sentència SQL; una versió obsoleta retorna 409.

## Càlcul

- Imports en EUR amb dos decimals, positius. Es treballa en cèntims enters.
- Equal: pes 1 per participant elegible.
- Coefficient: valor vigent de cada participant sota la revisió actual del model
  (ADR 0011/0012). Es normalitza entre els participants elegibles, tant en
  Percentage com en RelativeWeight. Si algun participant elegible no té valor
  vigent, el càlcul falla amb `allocation.coefficients.incomplete`. Pes total zero
  falla amb `allocation.weights.zero`.
- Arrodoniment pel mètode del residu més gran: cada finca rep la part entera de
  cèntims; els cèntims restants s'assignen en ordre de residu decreixent, amb
  desempat per nom de finca i identificador. La suma sempre és exacta.

## Finques arxivades

Una finca és exclosa d'un càlcul a l'instant T si la darrera auditoria d'arxiu
amb At ≤ T és Archived. Si es restaura, torna a participar des de la restauració.
Els càlculs ja consolidats en futurs increments conservaran una instantània i no
es recalcularan.

## Verificació

Proves unitàries del calculador (sumes exactes, desempats, exclusions), del
servei amb dobles i de repositori amb PostgreSQL real: permisos, aïllament,
versions concurrents i exclusió per arxiu.
