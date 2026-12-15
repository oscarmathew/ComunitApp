# ADR 0049 · Abonaments de proveïdors i ajustos entre exercicis

## Decisió

L’administrador de la comunitat pot aplicar manualment un ingrés d’extracte a una factura, totalment o parcialment. La factura ha de constar com a pagada íntegrament amb moviments de data igual o anterior a l’ingrés. Es conserven la factura i el pagament originals. El motiu és obligatori i una possible duplicació bancària s’ha de confirmar de manera explícita.

L’import en EUR ha de ser positiu, amb un màxim de dos decimals. No pot excedir ni el disponible del moviment bancari ni la part de la factura encara abonable. Cada assignació es confirma per separat. Els abonaments i els cobraments de rebuts comparteixen disponible i revisió. Un ingrés de 100 € amb 40 € assignats a un abonament deixa 60 € per a les assignacions següents.

## Exercicis i informes

L’abonament té la data de l’ingrés. Si hi ha un límit d’exercici definit pels pressupostos entre la factura i l’ingrés, es mostra com a ajust d’exercicis anteriors. En absència d’un límit conegut s’aplica a la categoria de la factura. Es mostra el tractament abans de confirmar i es conserva la decisió registrada. Convé definir els exercicis de la comunitat abans de conciliar dades històriques.

- L’informe d’assemblea, el CSV i el nou tancament mostren els abonaments en negatiu. Els ajustos d’exercicis anteriors es desglossen separadament i queden fora de l’execució del pressupost actual.
- Una factura de 300 € amb un abonament de 40 € dins del mateix exercici representa 260 € de despesa neta. Si després del tancament hi ha un altre abonament de 100 € en el següent exercici, el tancament conserva 260 € i el nou exercici inclou un ajust de −100 €.
- Tresoreria inclou la part conciliada de l’ingrés una sola vegada. L’abonament no liquida cap rebut ni canvia el saldo confirmat pel banc.

## Controls i auditoria

L’API de la fila bancària exposa la consulta, la confirmació i l’anul·lació sota `supplier-credits`. Les escriptures exigeixen CSRF i autorització de comunitat. La transacció pren el bloqueig financer, comprova de nou saldos, revisió i exercici i rebutja formularis obsolets. Repetir la mateixa petició amb la mateixa clau recupera el resultat original.

Les assignacions i anul·lacions conserven autor, instant i motiu en registres protegits contra canvis i esborrats. No es pot desfer un pagament amb abonaments actius ni ignorar un ingrés que tingui imports assignats. Els extractes amb historial no es poden eliminar. El bloqueig del tancament depèn de la data de l’ingrés, de manera que una factura d’un exercici tancat pot rebre un abonament posterior sense modificar l’exercici original.

Resten fora d’aquest flux les factures pendents o només pagades parcialment, els abonaments sense moviment bancari, altres ingressos sense rebut i les transferències entre comptes propis.
