import { Routes } from '@angular/router';

// The shell renders the section; Router owns its query URL and browser history.
export const routes: Routes = [
  { path: '', children: [] },
  { path: '**', redirectTo: '' },
];
