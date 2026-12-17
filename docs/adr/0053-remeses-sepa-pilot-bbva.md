# ADR 0053 · Remeses SEPA del pilot BBVA

## Format i presentació del pilot

La comunitat pilot figura al portal de BBVA Empreses com a creditora de remeses
CORE emeses per la gestoria. Per al generador farem servir SEPA CORE en EUR,
Quadern AEB 19-14, amb el missatge XML `pain.008.001.08`. La guia de referència
és l’edició d’octubre de 2025 del Rulebook 2025.
[Guia del BBVA](https://assets.caasbbva.com/content/dam/caas/spain/net-empresa/documents/descarga-ficheros/adeudos-directos-sepa-basico/es-es/AEB_19.14_Adeudos_Core_XML.pdf).

L’administrador revisarà i descarregarà el lot des de ComunitAPP. La pujada i la
signatura es faran al BBVA des de «Cobros → Subir fichero adeudos». Es registrarà
la presentació abans de conciliar l’abonament i les devolucions amb extractes.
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
- Abans del primer cobrament real, confirmar les facultats de pujada i signatura
  del compte, l’acceptació del lot al BBVA i l’autorització de la comunitat.

La tria entre generació pròpia i un proveïdor continua oberta. El contracte
`ISepaFileGenerator` mantindrà el format bancari separat de la preparació i la
conciliació dels lots.
