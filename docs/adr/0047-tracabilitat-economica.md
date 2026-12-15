# ADR 0047 · Traçabilitat econòmica i revisió d’exercicis

## Decisió

Cada funcionalitat econòmica ha de permetre seguir un import de l’informe fins al registre d’origen i les seves rectificacions dins de la mateixa comunitat. La revisió ha de poder distingir la data econòmica de l’instant en què l’usuari ha registrat l’operació.

Per a les noves escriptures cal conservar la comunitat, la referència estable, l’actor i l’instant UTC. Cal identificar l’origen i les versions aplicables, inclosos els imports en cèntims o decimals exactes, la moneda i la data civil quan pertoqui. Cada rectificació o anul·lació ha de conservar l’original, la relació amb el canvi i el motiu. L’operació i el seu historial es confirmen en una mateixa transacció. Les proves han de cobrir reintents, concurrència, permisos, aïllament i reversió de la transacció si falla el registre.

Els historials de cada mòdul són la font de les consultes. Evitem duplicar dades bancàries o personals en logs i registres genèrics. La preparació per a una auditoria no concedeix permisos nous ni implica una certificació comptable.

## Proteccions implementades

La migració PreserveAuditEvidence impedeix amb PostgreSQL modificar o esborrar les revisions de categories i coeficients, les correccions de titularitat, l’historial d’accés comunitari i els perfils d’importació. Els canvis legítims creen entrades noves. Les proteccions de despeses, cobraments, devolucions, rebuts i saldos confirmats continuen als seus mòduls.

La capçalera d’un extracte conserva compte, empremtes i dades d’importació. Una fila pendent pot passar a revisada una sola vegada, conservant els valors importats, fins i tot si algun camp era nul. Les comprovacions existents exigeixen autor, instant i versió. Els cobraments i pagaments es vinculen en registres separats.

L’[ADR 0045](0045-eliminacio-extractes-pendents.md) manté l’excepció per a extractes totalment pendents sense dependències. El repositori valida el lot sencer i registra l’eliminació abans d’esborrar les files i la capçalera. La base de dades rebutja l’esborrat de files revisades i exigeix la traça prèvia de la mateixa comunitat i lot.

Aquests controls cobreixen les operacions UPDATE i DELETE ordinàries. No proven la integritat anterior a la migració ni protegeixen contra un administrador de la base de dades que pugui desactivar els controls. Abans del pilot cal separar els privilegis de migració dels de l’aplicació, restringir TRUNCATE i verificar restauracions.

## Revisió bancària prèvia

L’administrador de la comunitat pot consultar `GET /api/communities/{community}/financial-years/{start}/review`. El servidor resol les dates a partir del pressupost i llegeix les dades en una instantània consistent. A Pressupost → Seguiment es mostra l’exercici aprovat seleccionat complet, independentment de la data de tall de la comparativa pressupostària.

Per a cada compte registrat es mostra la darrera revisió del saldo del dia exacte de fi d’exercici. Un saldo de zero és una confirmació vàlida. Es compten les files vàlides no ignorades per data d’operació inclusiva, els pendents totals o parcials i els errors del període. Les files sense data es mostren separadament a escala de compte perquè no es poden atribuir a cap exercici. Els recomptes reflecteixen la conciliació vigent en el moment de la consulta. No acrediten cobertura bancària completa ni reprodueixen un estat històric aprovat.

## Criteris pendents per al tancament anual

- Separar el tancament de l’exercici de la confirmació d’un saldo bancari per compte. Conservar el període, la data de tall, la versió de l’informe i les dades necessàries per reproduir els totals aprovats encara que canviïn els noms de les categories.
- Provar que un canvi posterior de titular, categoria o conciliació no reescrigui la versió aprovada. Validar els ajustos entre exercicis, la reobertura i els permisos abans d’activar bloquejos.
- Mostrar per separat les diferències de saldo, els moviments pendents o parcials, els errors, els possibles duplicats i els justificants pendents. Cada indicador ha de mostrar l’abast, la data i els registres que l’expliquen. Si falta cobertura bancària o documental, indicar que la comprovació no es pot fer.
- Verificar que l’exportació del període quadri amb l’informe i permeti seguir les operacions i els seus canvis. Registrar la generació i limitar dades i documents a l’abast autoritzat. Vincular la versió aprovada a l’acta quan estigui disponible.
- Qualsevol accés extern requereix una decisió específica de permisos, amb abast per comunitat i exercici, caducitat, revocació i registre de consultes i descàrregues.
