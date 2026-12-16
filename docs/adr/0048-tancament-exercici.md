# ADR 0048 · Tancament de l’exercici

## Decisió

L’administrador de la comunitat revisa l’exercici des de Pressupost → Seguiment. La revisió és un pas de la interfície i no immobilitza dades. L’exercici continua obert fins a la confirmació. El servidor exigeix que hagi acabat segons la data civil de la comunitat i que la darrera versió del pressupost estigui aprovada.

Cal conciliar completament els moviments bancaris vàlids no ignorats del període. Una assignació parcial, una fila amb error del període o una fila sense data pendent de revisar impedeixen el tancament. Les files sense data apareixen a part perquè no es poden atribuir a cap exercici. Es mantenen les exclusions explícites auditades de la revisió d’extractes.

Les factures i els rebuts identificats poden quedar pendents. Per exemple, una factura de desembre de 20 € pagada amb 10 € al desembre i 10 € al gener apareix amb 10 € pendents al tancament de desembre, encara que la consulta vigent al gener ja mostri zero.

## Confirmació i historial

El saldo bancari confirmat només es presenta quan correspon exactament al darrer dia. L’absència de confirmació genera un avís. La plataforma no pot demostrar que s’hagin importat tots els moviments. Per això es demana la confirmació expressa de cobertura dels extractes i la referència de l’acord d’aprovació dels comptes. No es verifica el contingut de l’acta.

La petició POST a `/api/communities/{community}/financial-years/{start}/close` exigeix autenticació, administració local i CSRF. La transacció serialitza el tancament amb les escriptures financeres i recalcula la revisió. Si l’empremta dels comptes, pressupost i detall econòmic ha canviat, cal tornar a consultar. Un reintent idèntic recupera la mateixa confirmació. La combinació de comunitat i exercici és única.

Es conserva la revisió amb l’autor, l’instant UTC, l’acord, els comptes i els totals, juntament amb el detall de despeses, categories, rebuts i identificadors de moviments. Després del tancament la consulta retorna aquesta versió. Els totals corresponen a despeses datades i rebuts amb venciment dins de l’exercici. Els pagaments i devolucions posteriors a la data final no canvien els pendents a aquella data. Els registres operatius continuen mostrant el saldo pendent vigent.

## Proteccions i límits

PostgreSQL bloqueja les altes i rectificacions retroactives de despeses, pressupostos, quotes i rebuts, les importacions amb moviments del període, els canvis de saldo confirmat i les modificacions de conciliacions amb data bancària tancada. Una operació bloquejada retorna un conflicte HTTP 409. Un extracte mixt amb files tancades es rebutja dins la mateixa transacció. Les assignacions i devolucions amb moviment bancari posterior són possibles encara que el document sigui anterior.

El tancament és definitiu en aquesta versió. L’[ADR 0049](0049-abonaments-proveidors.md) regula els abonaments entre exercicis. La reobertura excepcional, els altres ajustos, la vinculació documental i l’exportació completa resten pendents. La referència de l’acord i la revisió conservada no acrediten per si soles una auditoria externa.
