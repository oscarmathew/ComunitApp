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
les oficines 0000 i 9999 rebutjades pel BBVA.

Rebuts mostra el perfil vigent i n’omple el creditor a la previsualització.
Mentre calgui compatibilitat, la consulta admet el creditor indicat a mà.
Desar o generar un lot haurà de comprovar el perfil vigent al servidor.

Queden pendents de confirmar pel responsable: si cal més d’un perfil de
cobrament per comunitat, com tractar rebuts associats a comptes diferents, les
dades del presentador del pilot i quan es reserva i s’allibera un rebut.

## Rebuts retornats

Un rebut retornat pel banc no torna a entrar automàticament en cap lot.
L’administració ha de poder esbrinar el motiu de la devolució i, quan ho
decideixi, tornar-lo a emetre en un lot nou. El mecanisme concret es definirà
abans de desar lots.
