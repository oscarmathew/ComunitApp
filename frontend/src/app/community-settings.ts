/// <reference types="@angular/localize" />
import { ChangeDetectionStrategy, Component, input, output } from '@angular/core';
import { NgIcon, provideIcons } from '@ng-icons/core';
import { lucidePencil } from '@ng-icons/lucide';
import { CommunitySummary } from './session.service';
import { CommunityBoard } from './community-board';
import { CoefficientReview } from './coefficient-review';
import { CoefficientPolicy } from './coefficient-policy';
import { CommunityForm } from './community-form';
import { UI_IMPORTS } from './shared/ui-imports';

export type CommunitySettingsView =
  'view' | 'edit' | 'coefficient-policy' | 'coefficient-review' | 'board';

@Component({
  selector: 'app-community-settings',
  viewProviders: [provideIcons({ lucidePencil })],
  imports: [
    NgIcon,
    CommunityBoard,
    CoefficientReview,
    CoefficientPolicy,
    CommunityForm,
    ...UI_IMPORTS,
  ],
  templateUrl: './community-settings.html',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class CommunitySettings {
  readonly community = input<CommunitySummary>();
  readonly view = input<CommunitySettingsView>('view');
  readonly viewChange = output<CommunitySettingsView>();
  readonly saved = output<string>();
  readonly refreshRequested = output<void>();
  protected readonly noCommunityLabel = $localize`Sense comunitat assignada`;
}
