import { ChangeDetectionStrategy, Component } from '@angular/core';
import { LegalDocument, LegalSection } from '../../legal-document';

const CONTACT_URL = 'https://github.com/aedin-bashar';

@Component({
  selector: 'app-privacy-page',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [LegalDocument],
  template: `
    <app-legal-document
      title="privacy.title"
      updated="privacy.updated"
      intro="privacy.intro"
      [sections]="sections"
      otherLink="/legal/terms"
      otherLabel="legal.termsLink"
    />
  `,
})
export class PrivacyPage {
  protected readonly sections: readonly LegalSection[] = [
    {
      heading: 'privacy.controller.h',
      body: ['privacy.controller.b'],
      link: { href: CONTACT_URL, label: 'privacy.controller.link' },
    },
    { heading: 'privacy.data.h', body: ['privacy.data.b'] },
    { heading: 'privacy.basis.h', body: ['privacy.basis.b'] },
    { heading: 'privacy.analysis.h', body: ['privacy.analysis.b'] },
    { heading: 'privacy.retention.h', body: ['privacy.retention.b'] },
    { heading: 'privacy.rights.h', body: ['privacy.rights.b'] },
    { heading: 'privacy.processors.h', body: ['privacy.processors.b'] },
    { heading: 'privacy.security.h', body: ['privacy.security.b'] },
    { heading: 'privacy.changes.h', body: ['privacy.changes.b'] },
  ];
}
