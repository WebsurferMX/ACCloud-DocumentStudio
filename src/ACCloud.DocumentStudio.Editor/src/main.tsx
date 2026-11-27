import { StrictMode } from 'react';
import { createRoot } from 'react-dom/client';
import { App } from './App';
import { takeTokenFromHash } from './api';
import './styles.css';

// Antes de pintar: el token llega en el fragmento (#token=…) y se quita de la URL.
takeTokenFromHash();

createRoot(document.getElementById('root')!).render(
  <StrictMode>
    <App />
  </StrictMode>
);
