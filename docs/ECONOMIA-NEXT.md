# P1.3 · Continuïtat econòmica

La correcció dels titulars reconstruïts es desenvolupa abans d’afegir noves operacions. La proposta de connector de lectura és a l’[ADR 0054](adr/0054-sincronitzacio-bancaria-lectura.md). La sincronització aporta moviments, però no resol per si mateixa la classificació dels ingressos.

## Ingressos sense rebut · proposta pendent de confirmar

L’administrador classifica manualment l’import disponible d’un ingrés com a altre ingrés, amb motiu i historial. L’import apareix separat dels cobraments de rebuts i de les despeses. La proposta s’ha sotmès al responsable abans d’implementar els seus efectes monetaris.

Cas base del ROADMAP amb un ingrés de 150 €. S’imputen 100 € a un rebut i els altres 50 € queden disponibles. Només després de la confirmació explícita dels 50 € com a altre ingrés es mostren 150 € conciliats. El registre de rebuts conserva 100 € cobrats.

## Mapa d’implementació després de confirmar el tractament

- Aplicar els bloqueigs comunitari i financer, permisos d’administració, revisió optimista i clau de petició idempotent.
- Crear registre i anul·lació immutables amb motiu, autor, instant i FK de comunitat i fila bancària. Impedir modificar l’evidència original i operar retroactivament sobre exercicis tancats.
- Ampliar credit_totals i CreditState. Els cobraments, abonaments de proveïdor i altres ingressos comparteixen el mateix disponible i revisió. Provar que dos administradors no poden consumir dues vegades el mateix sobrant.
- Integrar la classificació a la revisió d’extractes, pendents, tresoreria i indicadors. Revisar també l’eliminació de lots i els bloqueigs d’ignorar moviments.
- Afegir els imports al detall congelat i als totals nous del tancament. Conservar «No disponible» als tancaments antics. Exportar ID, data, import i origen en la modalitat estàndard i estendre la traça.
- Provar l’ingrés mixt de 150 €, import superior al disponible, anul·lació, reintent, permisos revocats, una altra comunitat i exercicis no naturals.
- Mantenir les transferències internes separades. Confirmar com enllaçar les dues potes, dates diferents i comissions abans d’implementar-les.
- Per a comissions i retorns agrupats o parcials, conservar devolució conciliada, revisió manual i historial intacte segons les decisions vigents.

La infraestructura actual que s’ha de reutilitzar inclou CreditState, credit_totals, SupplierCreditRepository, TreasuryRepository, YearEndLedger, YearEndRepository.Export i YearEndExportWriter.
