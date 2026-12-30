import { ChangeDetectionStrategy, Component } from '@angular/core';
import { LegalDocument, LegalSection } from '../../legal-document';

@Component({
  selector: 'app-terms-page',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [LegalDocument],
  template: `
    <app-legal-document
      title="terms.title"
      updated="terms.updated"
      intro="terms.intro"
      [sections]="sections"
      otherLink="/legal/privacy"
      otherLabel="legal.privacyLink"
    />
  `,
})
export class TermsPage {
  protected readonly sections: readonly LegalSection[] = [
    { heading: 'terms.service.h', body: ['terms.service.b'] },
    { heading: 'terms.account.h', body: ['terms.account.b'] },
    { heading: 'terms.use.h', body: ['terms.use.b'] },
    { heading: 'terms.limits.h', body: ['terms.limits.b'] },
    { heading: 'terms.content.h', body: ['terms.content.b'] },
    { heading: 'terms.availability.h', body: ['terms.availability.b'] },
    { heading: 'terms.termination.h', body: ['terms.termination.b'] },
    { heading: 'terms.changes.h', body: ['terms.changes.b'] },
  ];
}
