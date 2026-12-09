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
