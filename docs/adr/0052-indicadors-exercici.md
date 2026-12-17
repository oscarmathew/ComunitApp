# ADR 0052 · Indicadors per exercici

Estat: backend i interfície implementats. 16 de desembre de 2026. Pendent de
validar amb el pilot les definicions de diferència bancària i possibles duplicats.

## Context

El full de ruta demana indicadors per exercici: data de tall, cobertura,
diferències bancàries, pendents, errors i possibles duplicats. L'ADR 0038 diu
que la data del darrer moviment no acredita fins quan el banc ha informat. Per
això no es pot presentar una «cobertura» calculada. L'ADR 0047 ja defineix els
recomptes per exercici i l'ADR 0017 defineix els possibles duplicats.

## Decisió

`GET /api/communities/{id}/financial-indicators?start=AAAA-MM-DD` retorna els
indicadors d'un exercici pressupostari. Només hi accedeix l'administració de
la comunitat, i la resposta no es desa en memòria cau. Una persona sense permís,
una altra comunitat o un exercici inexistent responen 404.

- **Exercici per defecte.** Sense `start`, es tria l'exercici que conté el dia
  civil actual a la zona de la comunitat. Si no n'hi ha cap, es tria el darrer
  exercici començat. Si no hi ha pressupost, la resposta és 404.
- **Data de tall.** És el primer dels dos dies: el final de l'exercici o avui.
  També s'indica si l'exercici està tancat. Un exercici tancat reutilitza la
  fotografia desada per als recomptes.
- **Pendents i errors.** Són els recomptes de la revisió d'exercici (ADR 0047).
  Les files sense data es mostren a part.
- **Cobertura.** No es calcula. Per a cada compte es mostra la data d'operació
  del darrer moviment vàlid de l'exercici i l'instant de l'última importació.
- **Saldo bancari.** La diferència es calcula així: saldo confirmat al final de
  l'exercici − saldo confirmat el dia anterior a l'inici − suma dels moviments
  importats.
  - Es fa servir la darrera revisió de cada saldo.
  - Només sumen les files vàlides i no ignorades amb data dins l'exercici. Les
	files amb errors no tenen import fiable i no hi sumen.
  - Si falta algun dels dos saldos, es mostra «No es pot comprovar». No es
	tracta com a zero.
  - És una ajuda de revisió: no modifica cap saldo ni l'ADR 0038, que continua
	sense sumar el net al saldo confirmat.
- **Possibles duplicats.** Es compten els grups de files vàlides no ignorades
  del mateix compte i exercici amb data, import, concepte i referència iguals.
  És el mateix criteri de l'ADR 0017 i inclou les files del mateix lot. Es
  retorna el recompte complet i una mostra de 20 grups. No s'elimina ni es
  marca res automàticament.

Totes les consultes noves són LINQ amb `CanAdminister` i filtre per comunitat.
`treasury_closings` es llegeix com a model de lectura exclòs de les migracions.
Els imports viatgen com a text decimal amb dos decimals.

La interfície mostra una targeta a Economia → Resum, amb una taula per compte i
enllaços a Extractes i a la revisió de l'exercici. Al mòbil la taula es desplaça
dins d'una regió accessible amb el teclat.

### Detall de les files

`GET /api/communities/{id}/financial-indicators/rows?account=…&kind=…&start=…`
retorna, paginades (màxim 100 per pàgina), les files que expliquen cada
indicador d'un compte. Manté els mateixos permisos, la mateixa resposta 404 i
l'absència de memòria cau.

- `movements`: les files que sumen al moviment net.
- `pending`: les files vàlides de l'exercici sense assignació completa
  d'ingrés o de càrrec i sense devolució vigent, igual que la revisió de
  l'exercici.
- `errors`: les files amb errors dins l'exercici i totes les files sense data
  del compte.
- `duplicates`: totes les files dels grups de possibles duplicats, ordenades per
  grup.

Les consultes són LINQ. Les vistes `credit_totals`, `debit_totals` i
`current_returns` es llegeixen com a models de lectura sense clau. Cada fila
obre la revisió del moviment existent; el detall no permet cap modificació.

## Conseqüències

- Les files ignorades no sumen. Si s'ignora un moviment bancari real, el saldo
  mostrarà una diferència. Cal confirmar amb el pilot que «ignorar» vol dir
  excloure de la comptabilitat i no només de la conciliació.
- Les files sense data no pertanyen a cap exercici. Per això apareixen al detall
  d'errors de qualsevol exercici fins que es corregeixin.
- La targeta permet triar qualsevol exercici pressupostari ja començat de la
  comunitat. Per defecte mostra l’exercici que tria el servidor. Envia la mateixa
  data d’inici al resum i al detall, i indica si l’exercici és en curs, pendent
  de tancar o tancat. Una resposta 404 per a un exercici triat o per a les files
  es mostra com a no disponible i no com a buida.
