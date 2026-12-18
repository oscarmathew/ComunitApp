# ADR 0053 · Remeses SEPA del pilot BBVA

## Format i presentació del pilot

La comunitat pilot figura al portal de BBVA Empreses com a creditora de remeses
CORE emeses per la gestoria. Per al generador farem servir SEPA CORE en EUR,
Quadern AEB 19-14, amb el missatge XML `pain.008.001.08`. La guia de referència
és l’edició d’octubre de 2025 del Rulebook 2025.
[Guia del BBVA](https://assets.caasbbva.com/content/dam/caas/spain/net-empresa/documents/descarga-ficheros/adeudos-directos-sepa-basico/es-es/AEB_19.14_Adeudos_Core_XML.pdf).

L’administrador revisarà i descarregarà el lot des de ComunitAPP. La pujada es
farà al BBVA des de «Cobros → Subir fichero adeudos». El compte del pilot
requereix dues signatures bancàries. La presidència, la secretaria i la
vicepresidència tenen persones autoritzades al banc segons el responsable
del pilot. Les facultats de signatura es gestionen al BBVA.

A ComunitAPP, el lot quedarà pendent de presentació mentre faltin signatures
o la confirmació del banc. L’administrador registrarà la presentació quan el
BBVA la confirmi. El cobrament i les devolucions es conciliaran amb extractes.
La sincronització de lectura del compte es podrà incorporar més endavant.

## Dades i validació

- Configurar per comunitat l’identificador complet del creditor i el compte de
  cobrament. Identificar el presentador separadament del creditor quan correspongui.
- Recuperar el registre dels mandats vigents abans de carregar dades reals.
  Conservar la referència, la data de signatura i l’evidència del mandat, i
  comprovar que es pot reutilitzar per al mateix creditor. Mantenir l’auditoria i
  aplicar la protecció d’IBAN definida a AGENTS.md.
- Validar l’XML contra l’esquema i les regles de la guia amb dades fictícies.
  Comprovar el nombre d’ordres, els imports, els identificadors i els reintents.
- Abans del primer cobrament real, comprovar el permís de pujada, el circuit de
  doble signatura, l’acceptació del lot al BBVA i l’autorització de la comunitat.

El pilot disposa d’un generador natiu darrere del contracte
`ISepaFileGenerator`. El primer increment admet comptes espanyols i mandats
sense modificacions. El contracte manté el format bancari separat de la
preparació i la conciliació dels lots.

El fitxer fictici s’ha validat amb els esquemes ISO i EPC. El responsable del
pilot confirma que disposa d’una eina de validació de fitxers al BBVA. La primera
prova ha retornat que el compte de l’ordenant ha de ser del Grup BBVA. La segona
prova ha descartat l’oficina receptora 0000 i els comptes ficticis amb codi
d’entitat 9999. El generador comprova els dígits interns del compte espanyol i
rebutja les oficines creditores 0000 i 9999 per a l’exportació BBVA. El portal
«Test de ficheros» del BBVA ha confirmat el format de la tercera mostra fictícia.
Ha comptat un fitxer correcte, cap d’incorrecte i dues ordres per un total de
23,50 €. L’acceptació del format i la presentació d’una remesa en ferm es
verifiquen per separat.

## Registre inicial de mandats

L’API restringeix les consultes, les altes i les revocacions a l’administració
de la comunitat. Exigeix protecció CSRF per escriure i una referència de
l’evidència del mandat. El registre original és immutable. La revocació conserva
motiu, actor i instant, i impedeix reutilitzar la mateixa referència amb el
mateix creditor dins de la comunitat.

L’IBAN es xifra amb AES-256-GCM i un secret de desplegament separat de
PostgreSQL. El xifrat vincula el valor a la comunitat i al mandat. L’API
retorna només els quatre darrers dígits. La gestió de mandats és a Persones.
El document acreditatiu privat queda pendent.

## Titular del compte del mandat

El propietari, el pagador i el titular del compte poden ser persones diferents.
El titular és un camp propi i obligatori del mandat. L’alta el proposa a partir
de la persona, però l’administració l’ha d’escriure tal com consta al mandat
signat. Es desa a `sepa_mandate_holders` amb versions consecutives, evidència,
actor i instant, i és de només addició. Cada canvi exigeix un motiu i la
confirmació que s’ha verificat amb el document. No s’accepta en un mandat
revocat. El nom ha de cabre en 70 caràcters després de la transliteració SEPA.

L’XML fa servir el titular vigent com a nom del deutor, no el pagador del rebut.
Un mandat registrat abans d’aquest canvi no té titular i bloqueja el cobrament
(`holder`) fins que se’n registra un. No hi ha migració automàtica. Abans del
primer cobrament real cal revisar el titular de tots els mandats existents.

Un fitxer generat ja conté el nom anterior. Mentre una línia no alliberada del
mandat sigui en un lot generat o descarregat, el canvi es rebutja
(`sepa.mandate.holder.inFile`): cal cancel·lar el lot abans. Un cop pujat o
presentat, el fitxer conserva el nom que s’hi va enviar i el canvi s’aplica als
lots següents.

**Titular revisat (A3).** El detall del lot exposa per línia la versió del
titular (`holderVersion`). La confirmació de generació envia, en l’ordre del
detall, els conceptes i les versions revisades. Si alguna versió ha canviat des
de la revisió, l’API respon 409 sense crear cap fitxer i la interfície recarrega
el lot per revisar-lo de nou. Una confirmació sense versions o amb un nombre
diferent de línies es rebutja amb 400.

**Instàntania del deutor (A4).** En generar, cada ordre desa a
`sepa_file_debtors` el mandat, la versió del titular i el nom exacte escrit a
l’XML, dins la mateixa transacció que el fitxer. La taula és immutable
(`comunitapp_preserve_audit_evidence`). El detall d’una línia inclosa en un
fitxer mostra sempre aquest deutor, encara que després el titular canviï o el
lot es cancel·li. Les línies d’esborranys mostren el titular vigent.

Les remeses generades abans d’aquest canvi es preserven: la migració reconstrueix
la instàntania (`reconstructed`) amb la darrera versió del titular registrada
fins a l’instant de verificació del fitxer, que és la que va usar el generador.
El nom es deriva d’aquesta versió amb la mateixa normalització. Si el fitxer és
anterior als titulars, no hi ha versió: la línia queda marcada `holder` i la
descàrrega es bloqueja fins que el lot es cancel·la i es torna a desar. Encara
no s’ha presentat cap remesa real, de manera que cap fitxer pujat no hi queda afectat.

## Previsualització del lot

Des de Rebuts emesos, l’administrador indica el creditor, el període de
venciments i la data prevista de cobrament. La consulta empra el saldo pendent
i la titularitat de la versió vigent del rebut. Cada rebut apareix una sola
vegada. Només compten al total els rebuts amb un únic mandat vigent del
pagador per al creditor indicat. Els casos sense mandat i amb més d’un mandat
vigent queden marcats com a bloquejats.

La previsualització és de consulta. La configuració del compte creditor, el
desament del lot, la prevenció de dobles presentacions i la generació del
fitxer bancari es regeixen pels passos pendents del full de ruta.

## Perfil creditor

Cada comunitat té un perfil creditor versionat a Configuració → Remeses SEPA.
Inclou el compte de tresoreria de cobrament, el nom i l’identificador del
creditor i, opcionalment, el nom i l’identificador del presentador. Només
l’administració de la comunitat el pot consultar i modificar, amb CSRF i
respostes `no-store`. Cada canvi afegeix una versió amb actor i instant UTC.
Les versions anteriors no es poden modificar ni esborrar. L’escriptura exigeix
la versió vigent i és idempotent si el contingut no canvia.

El perfil enllaça un compte existent de la mateixa comunitat amb clau composta,
sense duplicar comptes. L’IBAN creditor es xifra amb AES-256-GCM amb un context
lligat a la comunitat i al compte, diferent del dels mandats. L’API només en
retorna els quatre darrers dígits. En editar es pot conservar l’IBAN només si
el compte no canvia. Les validacions reutilitzen les del generador, incloses
la restricció de les oficines 0000 i 9999 només per a l’entitat 0182.

Rebuts mostra el perfil vigent i n’omple el creditor a la previsualització.
Mentre calgui compatibilitat, la consulta admet el creditor indicat a mà.
Desar o generar un lot haurà de comprovar el perfil vigent al servidor.

### Decisions del responsable (17/12/2026)

- **Perfils.** De moment, un sol perfil vigent per comunitat. El producte s’ha
  d’oferir a administradors de finques amb realitats desconegudes, per tant el
  model no pot impedir afegir més perfils. Cada lot ha de desar una còpia del
  perfil, la versió, el creditor i el compte usats, sense dependre del perfil
  vigent.
- **Comptes.** Es podran admetre rebuts o derrames cobrats a comptes diferents.
  Una comunitat pot marcar amb una estrella un únic compte preferit, que és el
  compte de cobrament proposat per defecte. Els contactes preferits fan servir
  la mateixa estrella.
- **Presentador.** En el pilot, el presentador és la mateixa comunitat. Es deixa
  en blanc i el fitxer usa les dades del creditor.
- **Reserves.** Un rebut queda reservat en desar l’esborrany. Cancel·lar un
  esborrany abans de generar el fitxer l’allibera de seguida. Després de
  generar-lo, només s’allibera amb una acció manual amb motiu. Una devolució
  l’allibera, però el rebut queda pendent de revisar. Un canvi de pagament
  mentre és en un esborrany obliga a revisar el lot.
- **Selecció de rebuts.** En preparar el lot, tots els rebuts a punt surten
  marcats i l’administració en pot desmarcar qualsevol abans de desar-lo. El
  rebut desmarcat continua pendent i torna a sortir a la previsualització
  següent. Motiu: de vegades un veí necessita uns dies per pagar, i ho fa per
  transferència o se li carreguen dos rebuts en una remesa futura. Enviar-lo
  igualment provocaria una devolució i la comissió bancària corresponent.
- **Rebuts pagats en part.** És un cas poc habitual, però el sistema l’admet. La
  remesa cobra només l’import pendent, mai l’import complet del rebut. La
  previsualització marca la fila com a «Parcialment cobrat» i mostra l’import
  original (`1c25835`). Si l’administració prefereix resoldre-ho a mà, pot
  desmarcar el rebut.

## Compte preferit

Cada compte bancari té la marca `IsPreferred`. Un índex únic parcial
(`IX_BankAccounts_PreferredPerCommunity`) garanteix com a màxim un compte
preferit per comunitat. Només l’administració el pot canviar, amb CSRF, dins
de la transacció amb bloqueig financer de la comunitat. Marcar-ne un altre
treu la marca de l’anterior, i la crida és idempotent. La marca no canvia el
perfil creditor desat: només el proposa en configurar-lo per primera vegada.

## Rebuts retornats

Un rebut retornat pel banc no torna a entrar automàticament en cap lot.
L’administració ha de poder esbrinar el motiu de la devolució i, quan ho
decideixi, tornar-lo a emetre en un lot nou. Proposta acceptada: el rebut queda
bloquejat com a «Retornat, pendent de revisar» fins que l’administració el marqui
com a cobrable de nou amb una nota. L’acció desa actor, instant i auditoria.

Implementació (`faa748e`). La previsualització marca `returned` qualsevol rebut
amb una devolució vigent sense revisió. Aquest bloqueig preval sobre els del
mandat i la fila no suma al total. L’administració hi registra una nota amb
`POST bank-returns/{id}/recollection`. La revisió es desa a
`return_recollections`, una per devolució i només d’addició, amb actor i instant.
Repetir la mateixa nota retorna la revisió desada i una nota diferent dona
conflicte. Una devolució anul·lada, desconeguda o d’una altra comunitat dona 404.
Una devolució posterior torna a bloquejar el rebut fins a una nova revisió.

## Emmagatzematge dels lots

Implementació de l’esquema (`9729274`). Un lot desat és un esborrany que reserva
els rebuts que conté. La capçalera (`sepa_batches`) és immutable i referencia la
versió del perfil creditor, que també és immutable; per això no en copia les
dades. Desa requestId i hash de la petició per a la idempotència, període, data
de cobrament, actor i instant. Cada línia (`sepa_batch_lines`) referencia el
rebut ordinari o la derrama, la finca, la versió revisada del rebut, el mandat,
el pagador i l’import, sempre amb claus compostes de la comunitat.

Un rebut només pot tenir una reserva activa, sigui quina sigui la versió. Ho
garanteixen dos índexs únics parcials sobre les línies no alliberades. Una línia
només admet un canvi: passar d’activa a alliberada, una sola vegada. No es pot
esborrar ni modificar. L’estat i la versió del lot surten de l’historial
`sepa_batch_events`, que només admet addicions. Hi ha `Created` (esborrany), `Generated`,
`Downloaded` i `Cancelled`, que exigeix motiu. El recompte i el total es calculen a partir de les línies.

La cancel·lació d’un esborrany alliberarà les línies a la mateixa transacció que
l’esdeveniment. Després de generar el fitxer, només s’alliberaran amb una acció
manual motivada o per una devolució. En aquest darrer cas, el rebut continua
bloquejat com a retornat fins que l’administració el revisi.

## Desament i cancel·lació dels esborranys

Implementació dels endpoints (`a4cb9a3`): `POST` i `GET` de `sepa-batches`,
`GET sepa-batches/{id}` i `POST sepa-batches/{id}/cancellations`, sota la
comunitat i només per a administradors. El servidor no confia en la selecció del
client. Dins de la transacció amb el bloqueig financer, rellegeix els candidats
amb les mateixes regles que la previsualització. Cada línia ha de coincidir amb
un candidat sense bloqueig en versió del rebut, mandat, import i pagador, i el
perfil i l’identificador de creditor han de ser els vigents. Qualsevol diferència
retorna conflicte sense desar res; desmarcar rebuts sí que es permet. El recompte
i el total es calculen al servidor.

La idempotència es basa en el requestId i un hash de la comunitat, l’actor i el
contingut. Un reintent idèntic retorna el lot desat, encara que hagi passat la
data de cobrament; un contingut diferent amb la mateixa clau dona conflicte. La
cancel·lació exigeix motiu i la versió vigent,
allibera les línies a la mateixa transacció i és idempotent per al mateix motiu
i actor.

Un rebut reservat apareix a la previsualització amb el bloqueig `reserved`, que
té prioritat sobre el de retornat i els de mandat. El detall del lot conserva les
dades revisades i indica a cada línia si s’ha alliberat o si el rebut ha canviat
després de desar (saldo pendent, versió o mandat revocat), perquè l’administració
ho revisi abans de generar el fitxer.

A la interfície (`90eb1b8`), la previsualització marca tots els rebuts a punt i
permet desmarcar-ne qualsevol. Només es pot desar si el creditor revisat és el
perfil vigent. Una confirmació mostra data, creditor, compte emmascarat, ordres,
import i exclosos abans de desar. Angular conserva el requestId mentre el
contingut no canvia; un conflicte descarta la revisió. Els lots es consulten a
Economia → Rebuts → Lots SEPA, amb llista i detall a l’URL, i el detall permet
cancel·lar l’esborrany amb motiu.

## Revisió i generació del fitxer (increment 4.2)

En desar, cancel·lar, generar i descarregar prenem primer el bloqueig d’accés
de la comunitat i després el financer. Si falla la comprovació final de permisos,
es desfà la transacció. Els totals es calculen amb cèntims de precisió arbitrària
o amb numeric a PostgreSQL. Revalidem la reserva, la versió i saldo del rebut,
el perfil creditor, el mandat únic vigent del titular, les devolucions pendents
i la data de cobrament al fus de la comunitat.

La comunitat presenta les quotes com a RCUR des del primer cobrament. Només
s’hi inclouen derrames cobertes pel mandat recurrent. Abans de generar, qui
administra revisa els conceptes de totes les pàgines i acredita per a totes les
línies la referència, signatura, creditor, titular, IBAN, vigència i evidència.
Conservem actor i instant al fitxer vinculat als mandats reservats. La confirmació
es repeteix per lot. Si manca acreditació, cal excloure el rebut i obtenir un
mandat nou. La custòdia del document privat queda pendent.

El concepte usa el mes i any de venciment de la quota o la referència de la
derrama. Es normalitza a l’alfabet SEPA i es reserva espai per a la indicació
de pagament parcial i la finca dins dels 140 caràcters. El servidor contrasta
els conceptes revisats amb els vigents i en conserva una còpia per línia.

Abans de treure accents, el text es translitera: «·» i «ŀ» passen a «.» i «l.»,
«&» a «i», l’apòstrof tipogràfic a «'», i «º» i «ª» a «o» i «a». Aquesta decisió la va
confirmar el responsable el 17/12/2026. Si el nom del pagador no cap en 70 caràcters o
conserva símbols no admesos, o si el concepte no es pot escriure, el rebut queda
bloquejat de forma individual a la previsualització i al desament. La resta del lot no en queda afectada.

Un lot té un sol XML, xifrat amb AES-GCM i vinculat a comunitat i lot.
En una mateixa transacció desem el format, els bytes protegits, l’empremta
SHA-256, els conceptes i l’esdeveniment de generació. Reintentar retorna
el detall existent. Cada descàrrega autoritzada comprova la integritat i
registra el lliurament del servidor, sense garantir que el navegador l’hagi
desat. Les reserves continuen actives.

Si un mandat deixa de ser vàlid, bloquegem la descàrrega. Per cancel·lar
un lot generat o descarregat cal motiu i confirmació explícita que ningú
l’ha pujat al banc. Cal destruir les còpies locals. Si ja s’ha pujat, fins
i tot pendent d’autorització, cal gestionar la incidència al banc i
registrar-la a la conciliació. La descàrrega no acredita presentació ni cobrament.

## Abast per entitat bancària

El generador SEPA CORE pain.008.001.08 admet comptes espanyols de diferents
entitats. Comparteix les validacions de l’IBAN i els dígits de control interns.
La regla d’oficines del pilot depèn del codi d’entitat del compte creditor.
L’acceptació del fitxer s’ha de validar amb cada entitat. Si un banc demana
un altre format, cal seleccionar-lo explícitament i preservar-lo al lot.

Cada comunitat pot canviar el compte del perfil creditor versionat. Es manté
un perfil vigent per comunitat. El contracte del compte determina les
autoritzacions de presentació. La doble signatura correspon al compte pilot.

Una quota emesa per a un compte concret només es pot conciliar en aquest
compte. Per això, la previsualització la bloqueja amb el motiu `account` si el
perfil vigent apunta a un altre compte. El desament la rebutja i el detall
d’un lot marca la línia com a canviada respecte al compte del perfil congelat,
cosa que impedeix generar i descarregar. Els rebuts sense compte assignat no
queden afectats.

La regularització de quotes antigues és manual, explícita i auditada, sense
migració automàtica. Rebuts emesos llista les quotes pendents amb un compte
diferent del perfil vigent. L’administrador en tria el compte nou de la
comunitat, n’indica el motiu i confirma la revisió. Cada canvi s’afegeix a
`ordinary_receipt_accounts` amb versió consecutiva, identificador de
petició, actor i instant, i `issued_receipts` exposa el darrer compte. El
compte original es conserva i l’historial és de només addició. Es rebutja si
la quota és anul·lada, reservada en un lot no alliberat, amb cobraments
vigents o en un exercici tancat. Els cobraments parcials es revisen abans; un
cobrament anul·lat no bloqueja. Un activador de PostgreSQL repeteix les regles
per a qualsevol escriptor. Després del canvi, els cobraments només es poden
conciliar al compte nou.

Cada ordre està limitada a 999.999.999,99 €, com al generador. Un rebut amb un
saldo superior queda bloquejat amb el motiu `amount` abans de reservar-lo, i
una línia antiga per sobre del límit bloqueja la generació. Si la clau SEPA no
està configurada o està mal formada, l’API respon 503 amb el codi
`sepa.key.unavailable`, sense detalls ni canvis d’estat. Si la clau és vàlida
però no correspon a les dades, l’API respon 409.

## Terminis per perfil bancari

ComunitApp no incorpora cap termini d’un banc concret com a regla general.
Cada compte de cobrament té uns terminis propis i versionats a
`sepa_bank_schedules`:

- dies hàbils d’antelació (0–15) i marge de seguretat intern (0–10);
- hora límit de presentació en minuts exactes i zona horària IANA;
- calendari bancari: TARGET2 (caps de setmana, 1 de gener, Divendres Sant,
  Dilluns de Pasqua, 1 de maig, 25 i 26 de desembre) o dies laborables;
- signatures necessàries (1–5), només informatives;
- referència opcional de la confirmació escrita de l’entitat.

Cada canvi afegeix una versió consecutiva amb actor i instant. Un activador
de PostgreSQL impedeix modificar-les o esborrar-les. Només els
administradors de la comunitat en poden consultar i desar, amb control de
versió esperada i revalidació del permís dins de la transacció.

El termini es calcula retrocedint l’antelació més el marge en dies hàbils
des de la data de cobrament i aplicant-hi l’hora límit a la zona indicada.
Si el canvi d’hora salta l’hora límit, s’avança fins a la primera hora local
vàlida; si la repeteix, s’agafa la primera ocurrència. La previsualització
del lot mostra la primera data possible, l’hora límit, les signatures i si la
data és inhàbil o fora de termini.

Mentre no hi hagi referència de confirmació, els terminis són una simulació
i la interfície ho indica. El càlcul és orientatiu i no bloqueja desar ni
generar lots: fer-ho seria una regla econòmica nova que requereix confirmar
primer els terminis amb l’entitat. Els festius autonòmics i locals no
hi són inclosos. El termini contractual i l’hora límit del BBVA estan
pendents de confirmació i no s’han introduït valors reals.

**Confirmació no heretable (M4).** Una confirmació del banc només cobreix els
termes amb què es va donar. Si una versió nova canvia l’antelació, l’hora
límit, la zona horària, el calendari o les signatures i manté la mateixa
referència, el servidor la rebutja (`sepa.schedule.confirmation.inherited`).
Cal indicar una confirmació nova o desar-la sense referència, com a simulació.
El formulari esborra la referència anterior quan es modifica un d’aquests
termes i ho explica. El marge de seguretat és intern i no forma part del
contracte: canviar-lo conserva la confirmació.

## Registre manual de presentació (5.1)

L’administrador registra fets ja produïts al banc. Des de Downloaded es pot
registrar Uploaded (pujat sense resultat), PendingApproval (pujat amb
autoritzacions pendents) o Submitted (presentació confirmada immediatament).
Uploaded admet PendingApproval o Submitted. PendingApproval admet Submitted.
Una confirmació directa acredita també la pujada. No hi ha cap crida al banc.

Cada registre conserva estat, data civil del banc, referència, localitzador
del justificant, actor i instant de registre. La data no pot precedir la
generació ni l’últim fet registrat ni ser futura al fus de la comunitat.
S’accepta registrar fets passats encara que el perfil o els mandats hagin
canviat. Les incidències s’han de resoldre amb l’entitat.

Des del primer registre bancari es bloquegen la descàrrega i la cancel·lació
local. Es mantenen les reserves i els saldos. Els resultats per ordre i la
conciliació requeriran operacions independents. El justificant es referencia
sense adjuntar documents ni incloure credencials.

## Resultats per ordre i conciliació (5.2)

L’EndToEndId és l’UUID de la línia en format N. Cada línia té historial i
versió independents del lot. El saldo del rebut prové sempre de comptabilitat.

- Després de la pujada es poden registrar rebuig o cancel·lació definitius
  per ordre. Cal que l’administrador confirmi la impossibilitat d’execució,
  indiqui el justificant i motivi l’acció. Només s’allibera aquesta línia.
- Després de la presentació es pot confirmar el vincle amb una imputació
  activa de l’extracte del compte original, mateix rebut i import exacte.
  Un abonament agrupat pot tenir diverses imputacions. Una coincidència
  parcial queda pendent. No es creen cobraments des del lot.
- Una devolució conciliada sobre la imputació vinculada requereix revisió
  manual amb motiu i justificant abans d’alliberar la reserva. No es pot
  anul·lar aquesta devolució sense rectificar primer l’alliberament.
- Una rectificació motivada afegeix un registre. Si s’havia alliberat la
  reserva, es recupera atòmicament, sempre que cap lot posterior hagi
  reservat el rebut. Cal resoldre qualsevol conflicte abans de continuar.
  Rectificar el vincle no modifica les imputacions de comptabilitat.

## Tancament manual de la revisió (5.4)

El tancament és una anotació administrativa independent de la presentació,
els saldos i les reserves. L’administrador confirma la revisió del lot sencer.
Cal que cada ordre tingui una imputació activa vinculada sense retorn vigent,
un rebuig o cancel·lació definitius, o una devolució conciliada i revisada.
Un lot completament rebutjat es pot tancar sense declarar-lo presentat.

Cada tancament conserva actor, instant i empremta de la revisió. L’empremta
inclou la versió bancària, les versions de les ordres i els canvis en les
imputacions i devolucions vinculades, incloses les anul·lades. Un canvi deixa
el tancament anterior a l’historial i marca el lot per revisar. Quan totes
les ordres tornen a estar resoltes, cal una nova confirmació manual.


### Contrast dels titulars reconstruïts

Les marques temporals de l’historial poden coincidir. La reconstrucció dels
fitxers antics és una estimació i el detall ho identifica amb
`debtorReconstructed`. En descarregar, es comprova el nom normalitzat contra
l’XML desxifrat i verificat amb SHA-256, enllaçant cada ordre amb el seu
EndToEndId. Una discrepància retorna 409 sense registrar la descàrrega.
Es conserva el fitxer original. Els fitxers nous continuen utilitzant la
instantània exacta desada en generar-los.
