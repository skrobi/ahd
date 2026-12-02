import { useLocation } from '../router/router';
import { EmptyState } from '../ui/components';

export function NotFound() {
  const { path } = useLocation();
  return <EmptyState icon="alert" title="Nie ma takiego widoku" description={`Adres ${path} nie odpowiada żadnemu ekranowi.`} />;
}
