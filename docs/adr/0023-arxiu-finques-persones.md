# ADR 0023 — Arxiu i restauració de finques i persones

## Estat
Acceptat.

## Context
Cal poder retirar finques i persones de l'operativa sense esborrar-les, preservant
titularitats, càrrecs i auditoria existents.

## Decisió
- Finques i persones tenen `IsArchived`; no hi ha esborrat físic.
- Accions `POST .../{id}/archive` i `POST .../{id}/restore` amb `{ version, reason }`,
  només per a administradors locals, condicionades a versió (409 si és obsoleta).
- Cada acció desa un registre immutable a `ArchiveAudits` (tipus, objectiu, versió
  resultant, acció, actor, instant UTC i motiu obligatori d'1 a 1000 caràcters) dins
  la mateixa transacció.
- No es pot arxivar una finca amb titularitats vigents (no rectificades i sense data
  final o amb data final igual o posterior a avui). Tampoc una persona amb titularitats
  vigents o accés comunitari actiu. Codis `property.archive.inUse` i `person.archive.inUse`.
- Les llistes excloen els arxivats per defecte; `includeArchived=true` els mostra.
  La consulta per identificador continua retornant-los.
- Les noves titularitats rebutgen finques o persones arxivades; les rectificacions
  històriques continuen permeses.

## Conseqüències
- Una persona amb un càrrec a la junta vigent (darrera revisió confirmada) no es pot arxivar.
- Les correccions de titularitat tampoc poden crear titularitats sobre finques o persones arxivades.

## Revisió del 9 de desembre de 2026

Arxiu/restauració i noves titularitats/rectificacions comparteixen el bloqueig
transaccional per comunitat amb accessos, invitacions i juntes. Els controls
s’apliquen dins de la transacció; dues peticions concurrents no poden deixar
una finca arxivada amb una titularitat nova vigent. «Avui» és la data civil de
la zona de comunitat, no la data UTC de l’auditoria.

No es poden crear ni acceptar invitacions, reactivar accessos ni nomenar càrrecs
sobre persones arxivades. Un esborrany de junta antic que les contingui s’ha de
revisar abans de desar/confirmar. Les invitacions prèvies no són acceptables
mentre la persona estigui arxivada; després de restaurar, continuen subjectes
a caducitat, revocació, emissor autoritzat i resta de validacions existents.

L’auditoria queda protegida també a PostgreSQL contra UPDATE/DELETE. Una
migració additiva PreserveArchiveHistory impedeix baixar més enllà d’aquest
punt si hi ha auditoria o entitats arxivades. No es reescriu la migració publicada.
Les respostes tardanes de la UI es descarten després de canviar de context.
Els globals també poden executar aquestes operacions segons ADR 0024.
