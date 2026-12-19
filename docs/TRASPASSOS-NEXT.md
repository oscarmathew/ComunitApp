# Traspassos entre comptes propis · proposta per al primer increment

Prioritat confirmada per al gener de 2027, perquè el pilot preveu obrir
el compte de reserva. Aquest document concreta una proposta revisable.
Les decisions financeres pendents s'han de confirmar segons AGENTS.md
abans d'implementar-ne els efectes. No hi ha encara API ni UI de traspassos.

## Comportament ja establert

Registrar moviments que ja consten als extractes de dos comptes de la
mateixa comunitat. El principal traspassat no és una despesa ni un altre
ingrés global. Les comissions són despeses separades. Conservar les dates
bancàries originals, autor, instant i historial de la classificació.

## Proposta mínima per confirmar

- Vinculació manual d'una sortida i una entrada en comptes diferents de
  la mateixa comunitat, en EUR i pel mateix import. Primera versió per a
  moviments complets encara sense conciliacions, amb tot l'import disponible.
- Primera versió amb la mateixa data d'operació a les dues files. Les dates
  diferents requereixen concretar abans la presentació dels diners en trànsit
  i els efectes als informes i tancaments per període. No canviar dates
  originals per fer-les coincidir.
- Si la comissió té un moviment propi, registrar-la amb el circuit de
  despesa i pagament existent. Un càrrec que inclou principal i comissió
  queda pendent fins que s'implementi la separació expressa d'imports.
- Confirmació expressa dels dos comptes, dues files i import. Cap vinculació
  automàtica per similitud. Dues operacions legítimes idèntiques continuen
  sent moviments diferents.
- Anul·lació completa de la vinculació amb motiu i historial immutable.
  No crea cap transferència inversa al banc. Retorna les dues files a
  pendents de revisar i conserva el registre original.
- Bloquejar altes o anul·lacions si afecten dates d'un exercici tancat.
  Reintentar una operació ja registrada ha de recuperar el mateix resultat,
  sense crear una segona vinculació.

Si el pilot necessita dates diferents des del primer increment, ampliar
el disseny abans de codificar aquestes regles. No donar per acceptada la
proposta només perquè estigui documentada.

## Encàrrec després de confirmar les regles

1. Llegir CreditState, les lectures del disponible de dèbits, FinancialPersistence,
   TreasuryRepository, YearEndLedger i els totals utilitzats per indicadors,
   tancament, eliminació de lots i agrupació de pendents. Inventariar tots
   els consumidors abans de tocar les vistes compartides.
2. Afegir registre immutable i anul·lació, amb FK compostes de comunitat,
   comptes, files i actor. Les dues files no poden correspondre al mateix
   compte. Validar import exacte sense arrodonir.
3. Consumir el disponible a les dues bandes amb el mateix bloqueig financer
   comunitari i una única transacció. Revisar les dues versions i permisos
   de nou en confirmar. Concurrència amb cobraments, pagaments, devolucions,
   abonaments i altres ingressos: una mateixa quantitat no es consumeix dos cops.
4. Afegir port i servei a Application, repositori a Infrastructure i API
   amb administració existent, CSRF i no-store. Reutilitzar els errors i
   el model idempotent dels altres ingressos.
5. UI a la revisió d'extractes amb selecció expressa de contrapartida,
   paginació i import, dates i comptes visibles. Proposta de coincidència
   diferenciada d'una vinculació confirmada. Historial i anul·lació motivada.
6. Tresoreria per compte ha de reflectir la sortida i l'entrada, amb totals
   de traspassos separats dels ingressos i despeses globals. El saldo bancari
   confirmat continua essent una evidència independent.
7. Ampliar fotografia congelada, totals i exportació amb origen i traça.
   Conservar «No disponible» als tancaments antics que no continguin el camp.
   Una classificació posterior no reescriu un tancament aprovat.
8. Provar amb PostgreSQL real: altra comunitat, compte igual, signe incorrecte,
   imports diferents, import parcial ja consumit, exercici tancat, permisos
   revocats, idempotència, concurrència, anul·lació, eliminació de lots i
   que un traspàs de 1.000 € no infla ni ingressos ni despeses en 1.000 €.
9. Verificar el circuit complet amb dades fictícies, totals d'exportació i
   renderitzat de UI en escriptori i mòbil. Actualitzar ECONOMIA-NEXT.md.
