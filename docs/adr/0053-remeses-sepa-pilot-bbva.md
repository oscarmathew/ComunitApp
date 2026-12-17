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

La tria entre generació pròpia i un proveïdor continua oberta. El contracte
`ISepaFileGenerator` mantindrà el format bancari separat de la preparació i la
conciliació dels lots.
