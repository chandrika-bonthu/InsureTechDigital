import { Routes } from '@angular/router';
import { AdjusterComponent } from './adjuster.component';
import { CustomerComponent } from './customer.component';

export const routes: Routes = [
  { path: '', redirectTo: 'adjuster', pathMatch: 'full' },
  { path: 'adjuster', component: AdjusterComponent },
  { path: 'adjuster/:id', component: AdjusterComponent },
  { path: 'customer/:id', component: CustomerComponent },
  { path: '**', redirectTo: 'adjuster' }
];
