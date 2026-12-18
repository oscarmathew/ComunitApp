/// <reference types="@angular/localize" />
import { HttpErrorResponse } from '@angular/common/http';

export function apiErrorMessage(error: unknown, fallback: string): string {
  if (!(error instanceof HttpErrorResponse)) return fallback;
  if (error.error?.code === 'yearEnd.closed')
    return $localize`Aquesta operació afecta un exercici tancat i no es pot desar.`;
  if (error.error?.code === 'sepa.key.unavailable')
    return $localize`El xifratge SEPA del servidor no està configurat. No s’ha desat cap canvi. Avisa l’administrador del sistema.`;
  if (error.status === 409 || error.error?.code === 'resource.conflict') {
    return $localize`Les dades han canviat. Recarrega-les abans de tornar a desar.`;
  }
  if (error.error?.code === 'validation.failed') {
    const codes = Object.values(error.error.errors ?? {}).flat();
    if (codes.includes('sepa.creditorIdentifier.invalid'))
      return $localize`Indica un identificador de creditor SEPA espanyol vàlid.`;
    if (codes.includes('sepa.mandate.reference.invalid'))
      return $localize`Revisa la referència SEPA del mandat.`;
    if (codes.includes('sepa.iban.invalid')) return $localize`Indica un IBAN espanyol vàlid.`;
    if (codes.includes('sepa.iban.required'))
      return $localize`Indica l’IBAN del compte de cobrament. Cal fer-ho en configurar-lo o en canviar de compte.`;
    if (
      codes.includes('sepa.settings.account.required') ||
      codes.includes('sepa.settings.account.notFound')
    )
      return $localize`Tria un compte bancari d’aquesta comunitat.`;
    if (codes.includes('sepa.settings.name.invalid'))
      return $localize`Revisa el nom. Admet fins a 70 caràcters sense símbols especials.`;
    if (codes.includes('sepa.settings.presenter.incomplete'))
      return $localize`Indica el nom i l’identificador del presentador, o deixa’ls tots dos en blanc.`;
    if (codes.includes('sepa.mandate.signedOn.invalid'))
      return $localize`La data de signatura no pot ser futura.`;
    if (codes.includes('sepa.mandate.evidence.invalid'))
      return $localize`Indica la referència del document acreditatiu.`;
    if (codes.includes('sepa.mandate.revocation.invalid'))
      return $localize`Indica el motiu de revocació.`;
    if (codes.includes('sepa.mandate.holder.invalid'))
      return $localize`Revisa el nom del titular. Admet fins a 70 caràcters sense símbols com € o <.`;
    if (codes.includes('sepa.mandate.holder.reason.invalid'))
      return $localize`Indica el motiu del canvi de titular.`;
    if (codes.includes('sepa.mandate.holder.inFile'))
      return $localize`El mandat és en un fitxer SEPA generat i pendent de pujar. Cancel·la aquell lot abans de canviar el titular.`;
    if (codes.includes('receipt.account.same'))
      return $localize`Tria un compte diferent de l’actual.`;
    if (codes.includes('receipt.account.target.invalid'))
      return $localize`Tria un compte bancari d’aquesta comunitat.`;
    if (codes.includes('receipt.account.reason.invalid'))
      return $localize`Indica el motiu del canvi, amb un màxim de 1.000 caràcters.`;
    if (codes.includes('receipt.account.confirmation.required'))
      return $localize`Confirma que has revisat la quota i el compte nou.`;
    if (codes.includes('receipt.account.batch'))
      return $localize`La quota és reservada en un lot SEPA. Cancel·la el lot abans de canviar el compte.`;
    if (codes.includes('receipt.account.paid'))
      return $localize`La quota té cobraments o devolucions. Revisa’ls abans de canviar el compte.`;
    if (codes.includes('sepa.schedule.lead.invalid'))
      return $localize`L’antelació ha d’estar entre 0 i 15 dies hàbils.`;
    if (codes.includes('sepa.schedule.safety.invalid'))
      return $localize`El marge intern ha d’estar entre 0 i 10 dies hàbils.`;
    if (codes.includes('sepa.schedule.cutoff.invalid'))
      return $localize`Indica l’hora límit en hores i minuts.`;
    if (codes.includes('sepa.schedule.timeZone.invalid'))
      return $localize`Indica una zona horària IANA vàlida, per exemple Europe/Madrid.`;
    if (codes.includes('sepa.schedule.calendar.invalid'))
      return $localize`Tria un calendari bancari de la llista.`;
    if (codes.includes('sepa.schedule.signatures.invalid'))
      return $localize`Les signatures necessàries han d’estar entre 1 i 5.`;
    if (codes.includes('sepa.schedule.confirmation.invalid'))
      return $localize`La referència de confirmació no pot superar els 200 caràcters.`;
    if (codes.includes('sepa.schedule.confirmation.inherited'))
      return $localize`Les condicions han canviat: la confirmació anterior del banc no les cobreix. Indica una confirmació nova o deixa-la buida.`;
    if (codes.includes('sepa.batch.dates.invalid'))
      return $localize`Revisa el període i la data prevista de cobrament.`;
    if (codes.includes('sepa.batch.collectionDate.invalid'))
      return $localize`La data de cobrament ha de ser avui o posterior.`;
    if (codes.includes('sepa.batch.tooMany'))
      return $localize`Redueix el període. La previsualització admet fins a 5.000 rebuts.`;
    if (codes.includes('sepa.batch.empty'))
      return $localize`Marca almenys un rebut amb mandat vigent per desar el lot.`;
    if (codes.includes('sepa.batch.profile.required'))
      return $localize`Configura el creditor SEPA i fes-lo servir a la previsualització abans de desar el lot.`;
    if (codes.includes('sepa.batch.items.invalid'))
      return $localize`La selecció de rebuts no és vàlida. Torna a previsualitzar el lot.`;
    if (codes.includes('sepa.batch.cancellation.reason.invalid'))
      return $localize`Indica el motiu de la cancel·lació, amb un màxim de 1.000 caràcters.`;
    if (codes.includes('dues.revision.overallocated'))
      return $localize`L’import ja consolidat supera el pressupost revisat en alguna finca o en el seu fons de reserva. Cal revisar els imports abans de consolidar més quotes.`;
    if (codes.includes('dues.revision.periods'))
      return $localize`Per recalcular el saldo, cal completar els períodes anteriors pendents de l’exercici. Consulta els venciments consolidats.`;
    if (codes.includes('dues.payers.required'))
      return $localize`Revisa i confirma el pagador de cada finca amb import pendent.`;
    if (codes.includes('dues.settings.required'))
      return $localize`Desa els comptes i les regles abans de revisar els pagadors.`;
    if (codes.includes('dues.month.consolidated'))
      return $localize`Aquest període ja està consolidat. Obre’l des de Venciments consolidats.`;
    if (codes.includes('dues.month.zero')) return $localize`La quota del període és de zero euros.`;
    if (codes.includes('dues.budget.inactive'))
      return $localize`Tria la versió aprovada del pressupost vigent el dia del venciment.`;
    if (codes.includes('dues.reserve.account'))
      return $localize`Tria un compte de reserva en EUR diferent del compte de cobrament.`;
    if (codes.includes('dues.account.invalid'))
      return $localize`Tria un compte de cobrament en EUR de la comunitat.`;
    if (codes.includes('dues.rules.required') || codes.includes('dues.rule.invalid'))
      return $localize`Revisa que cada partida tingui una regla de repartiment compatible.`;
    if (codes.includes('dues.total.invalid'))
      return $localize`El total ordinari de l’exercici ha de ser positiu i dins del límit de repartiment.`;
    if (codes.includes('assessment.schedule.total'))
      return $localize`La suma dels venciments ha de coincidir al cèntim amb el total de la derrama.`;
    if (
      codes.includes('assessment.installment.invalid') ||
      codes.includes('assessment.schedule.empty')
    )
      return $localize`Indica una data i un import positiu amb un màxim de dos decimals per venciment.`;
    if (codes.includes('allocation.name.duplicate'))
      return $localize`Ja hi ha una regla amb aquest nom en aquesta comunitat.`;
    if (codes.includes('allocation.coefficients.incomplete'))
      return $localize`Cal informar els coeficients de totes les finques participants elegibles al model actual.`;
    if (codes.includes('allocation.weights.zero'))
      return $localize`La suma dels pesos participants ha de ser positiva.`;
    if (codes.includes('allocation.participants.empty'))
      return $localize`No hi ha finques participants elegibles en aquest instant.`;
    if (codes.includes('allocation.amount.invalid'))
      return $localize`Indica un import positiu en EUR amb un màxim de dos decimals, separats per un punt.`;
    if (codes.includes('allocation.references.invalid'))
      return $localize`Revisa les finques i la categoria. No es poden afegir finques arxivades.`;
    if (codes.includes('expenseCategory.name.duplicate'))
      return $localize`Ja hi ha una categoria amb aquest nom en aquesta comunitat.`;
    if (codes.includes('expenseCategory.name.invalid'))
      return $localize`Revisa el nom de la categoria. Màxim 100 caràcters.`;
    if (codes.includes('community.timeZone.invalid'))
      return $localize`La zona horària no és vàlida.`;
    if (codes.includes('person.name.duplicate'))
      return $localize`Ja hi ha un veí o veïna amb aquest nom en aquesta comunitat.`;
    if (codes.includes('property.name.duplicate'))
      return $localize`Ja hi ha una finca amb aquest nom en aquesta comunitat.`;
    if (codes.includes('property.name.invalid') || codes.includes('community.name.invalid')) {
      return $localize`Revisa el nom i la seva longitud.`;
    }
    if (codes.includes('property.kind.invalid')) return $localize`El tipus de finca no és vàlid.`;
    if (codes.includes('property.archive.inUse'))
      return $localize`No es pot arxivar una finca amb titularitats vigents.`;
    if (codes.includes('person.archive.inUse'))
      return $localize`No es pot arxivar una persona amb titularitats vigents o accés actiu.`;
    if (codes.includes('archive.reason.invalid'))
      return $localize`Indica un motiu de com a màxim 1000 caràcters.`;
  }
  return fallback;
}
