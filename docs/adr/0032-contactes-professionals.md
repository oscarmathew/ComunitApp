# ADR 0032 · Contactes professionals per comunitat

## Estat

Acceptat.

## Context

La fase 3 demana una agenda de professionals (lampistes, ascensors, neteja…) i un contacte
preferit per comunitat. Es lliura en increments petits.

## Decisió

- Primer increment: entitat `Contact` per comunitat amb nom, ofici, telèfon, correu i notes
  opcionals, versió per a concurrència optimista i arxiu/restauració auditats (`ArchiveAudits`,
  `TargetKind = 'Contact'`), sense esborrat físic (com ADR 0023).
- Els membres de la comunitat consulten; només els administradors (locals o globals) creen,
  editen, arxiven o restauren. L'alta comprova permisos a la mateixa sentència SQL.
- API: `api/communities/{id}/contacts` amb llistat paginat (cerca per nom/ofici, ordre per
  nom o ofici), detall, alta, edició i `archive`/`restore` amb motiu.
- El contacte és independent de `Person` i dels comptes; no conté dades bancàries.
- Increments posteriors: contacte preferit per ofici, vincle amb incidències.

## Conseqüències

Migració `Contacts` amb taula nova i ampliació de la restricció `CK_ArchiveAudits_Target`.
