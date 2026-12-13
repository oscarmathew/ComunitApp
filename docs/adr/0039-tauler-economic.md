# ADR 0039 · Visió general d’Economia

## Objectiu

Distingir els saldos que el banc ha confirmat, els imports pendents,
els moviments ja conciliats i l’execució del pressupost. L’entrada a Economia
obre el tauler. El registre de despeses té una ruta pròpia amb `view=list`.
Els enllaços antics amb `section=expenses` continuen obrint el registre.

## Lectura i permisos

Una consulta d’administració per comunitat obté una instantània consistent
amb PostgreSQL en nivell Repeatable Read. La data de tall és la data civil
actual a la zona de la comunitat. Els totals es calculen sobre el conjunt
complet. La consulta retorna agregats sense noms de pagadors, referències
bancàries ni descripcions de moviments. Una consulta fallida mostra un
error amb reintent. No hi ha escriptures ni es generen avisos.

## Criteris de presentació

- Només se sumen saldos si tots els comptes tenen tancament confirmat a
  la mateixa data. Cada compte indica la seva data i import. El net
  posterior al tancament es consulta a Tresoreria ([ADR 0038](0038-tresoreria.md)).
- Els impagats són els rebuts amb saldo positiu vençuts abans d’avui o
  amb una devolució vigent. Una coincidència de tots dos criteris compta
  una sola vegada. Les despeses pendents mostren el saldo de les factures
  registrades fins avui, descomptant les assignacions vigents.
- El gràfic agrupa per mes d’operació els cobraments conciliats i les
  sortides per pagaments i devolucions, independentment dels tancaments.
  Mostra 3, 6 o 12 mesos incloent el mes en curs. Un guió diferencia un mes
  sense files vàlides d’un mes amb net zero. Els pendents són moviments
  vàlids, no ignorats i encara sense conciliació completa.
- Es pren l’última versió aprovada efectiva avui. El consum compara la
  despesa registrada amb les partides ordinàries. La reserva es mostra
  a part. L’indicador visual es limita al 100 %, però el percentatge i
  l’excés mantenen els valors reals. Sense pressupost vigent, el detall
  de despesa comença l’1 de gener i no es presenta un marge fictici.
- Els imports viatgen com a text decimal. La interfície suma cèntims
  enters i converteix a nombre de coma flotant només les proporcions
  visuals. Les cinc categories de més despesa es mostren individualment
  i la resta s’agrupa conservant el total.
