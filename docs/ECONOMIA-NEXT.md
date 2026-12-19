# P1.3 · Continuïtat econòmica

Prioritat revisada per al [pilot de gener de 2027](PILOT-GENER.md).
El primer increment està implementat. Els traspassos entre comptes propis
formen part de l'abast de gener perquè el pilot obrirà un compte de reserva.
Entorn de proves a mitjan gener i producció preparada a finals de gener.
Les altres ampliacions ajornables es reprenen a partir del febrer.

La correcció dels titulars reconstruïts es desenvolupa abans d’afegir noves operacions. La proposta de connector de lectura és a l’[ADR 0054](adr/0054-sincronitzacio-bancaria-lectura.md). La sincronització aporta moviments, però no resol per si mateixa la classificació dels ingressos.

## Ingressos sense rebut · primer increment implementat

L’administrador classifica manualment l’import disponible d’un ingrés com a altre ingrés, amb motiu i historial. L’import apareix separat dels cobraments de rebuts i de les despeses. La continuació ha estat autoritzada pel responsable. El tractament implementat es descriu a l’[ADR 0055](adr/0055-altres-ingressos.md).

Cas base del ROADMAP amb un ingrés de 150 €. S’imputen 100 € a un rebut i els altres 50 € queden disponibles. Només després de la confirmació explícita dels 50 € com a altre ingrés es mostren 150 € conciliats. El registre de rebuts conserva 100 € cobrats.

## Controls del primer increment

- Aplicar els bloqueigs comunitari i financer, permisos d’administració, revisió optimista i clau de petició idempotent.
- Crear registre i anul·lació immutables amb motiu, autor, instant i FK de comunitat i fila bancària. Impedir modificar l’evidència original i operar retroactivament sobre exercicis tancats.
- Ampliar credit_totals i CreditState. Els cobraments, abonaments de proveïdor i altres ingressos comparteixen el mateix disponible i revisió. Provar que dos administradors no poden consumir dues vegades el mateix sobrant.
- Integrar la classificació a la revisió d’extractes, pendents, tresoreria i indicadors. Revisar també l’eliminació de lots i els bloqueigs d’ignorar moviments.
- Afegir els imports al detall congelat i als totals nous del tancament. Conservar «No disponible» als tancaments antics. Exportar ID, data, import i origen en la modalitat estàndard i estendre la traça.
- Provar l’ingrés mixt de 150 €, import superior al disponible, anul·lació, reintent, permisos revocats, una altra comunitat i exercicis no naturals.
- Mantenir les transferències internes separades. Confirmar com enllaçar les dues potes, dates diferents i comissions abans d’implementar-les.
- Per a comissions i retorns agrupats o parcials, conservar devolució conciliada, revisió manual i historial intacte segons les decisions vigents.

La infraestructura actual que s’ha de reutilitzar inclou CreditState, credit_totals, SupplierCreditRepository, TreasuryRepository, YearEndLedger, YearEndRepository.Export i YearEndExportWriter.

## Registre de verificació de P1.3.1

Implementació completa del primer increment. Ruta de classificació manual
integrada a la revisió d’extractes, disponible compartit, anul·lacions
auditades, tresoreria, tancament i ZIP anual.

- 26 casos d’API amb PostgreSQL verificats (FinanceRepositoryTests,
  FinanceHttpTests, YearEndExportTests i OtherIncomeTests).
- A la passada final, 25 casos van passar i el cas del tancament antic va
  detectar que la seva simulació encara contenia el camp nou. Corregida la
  fixture, el cas antic i el cas de concurrència/eliminació han passat en
  repetir-los. Cap prova omesa.
- 46 casos Angular verificats en quatre fitxers. S’ha corregit l’espera de
  la recàrrega als tests nous i repetit el fitxer de revisió d’extractes amb
  un límit de 30 segons després d’un timeout de 5 segons sota càrrega.
- Build de producció i extracció i18n correctes (2.684 missatges).
- Chromium amb API simulada a 1440 × 900 i 390 × 844. Classificació, lectura
  d’historial, anul·lació, disponible recuperat i absència de desbordament
  horitzontal verificats.
- Totes les dades utilitzades són fictícies. Cap desplegament ni connexió
  bancària real. La migració s’ha validat en una base PostgreSQL dedicada.

El següent increment econòmic són els traspassos entre comptes propis,
inclosos a l'abast de gener. Abans d’implementar-los cal concretar la
vinculació de les dues potes, el tractament de dates diferents, les
anul·lacions i la separació de comissions. El principal no ha d'inflar
ingressos ni despeses globals. Preparar també el desplegament local
reproduïble i identificar els bloquejos de producció.

La [proposta de primer increment](TRASPASSOS-NEXT.md) concreta regles i
encàrrec revisables. El [desplegament local](DESPLEGAMENT-LOCAL.md) ja s'ha
assajat amb dades fictícies, incloent-hi còpia i restauració de claus.
