# ADR 0045 · Eliminació d'extractes totalment pendents

Estat: implementat. 15 de desembre de 2026.

## Context

Un extracte importat per error (compte equivocat, format mal detectat, fitxer
repetit) quedava a la llista sense cap manera de treure'l, encara que cap fila
s'hagués revisat. Els ADR 0016/0017 prohibeixen esborrar registres financers
consolidats; un extracte que només conté files pendents no n'és cap: no ha creat
despeses, vincles, pagaments ni devolucions.

## Decisió

- Un extracte es pot eliminar **només si cap fila té cap dependència**: totes són
  `Pending`, cap té despesa associada i cap és referenciada per assignacions de
  cobrament, devolucions, pagaments de despesa, regles de categoria ni revisions
  de grup. Si en té alguna, l'eliminació és un conflicte (409) i no canvia res.
  Una fila pendent amb pagaments o devolucions no compta com a pendent a efectes d'eliminació.
- `DELETE /api/communities/{id}/statements/{batchId}`: només administradors de la
  comunitat (si no, 404), CSRF obligatori, transacció amb el bloqueig financer de la
  comunitat i comprovació d'autorització a SQL. Repetir-la retorna 404.
- L'API exposa `canDelete` a cada extracte. La interfície mostra l'acció només
  quan és cert (llista i capçalera de la revisió) i demana confirmació explícita
  explicant que no s'ha incorporat cap moviment i que el fitxer es pot tornar a
  importar. Si el servidor respon 409, es refresca l'extracte i s'explica el motiu.
- **Auditoria immutable**: la taula `statement_batch_deletions` desa comunitat,
  extracte, compte, hash del fitxer, nombre de files, qui i quan l'havia importat,
  i qui i quan l'ha eliminat. No conserva cap contingut de files (descripcions,
  imports, referències), per minimització de dades. Un trigger impedeix
  modificar-la o esborrar-la; el `Down` de la migració es nega si hi ha registres.
- Les pistes de revisió (`statement_review_hints`) de les files eliminades
  s'esborren amb elles. Un cop eliminat, el mateix fitxer es pot tornar a importar
  i genera un extracte nou.

## Conseqüències

- Compleix l'esperit de l'ADR 0017: res de consolidat s'elimina i l'acció és traçable.
- Un extracte amb qualsevol fila revisada, ignorada, pagada o retornada queda
  protegit; es corregeix amb les anul·lacions i rectificacions existents.
- `canDelete` es calcula per pàgina de la llista, cosa acceptable per al volum del pilot.
