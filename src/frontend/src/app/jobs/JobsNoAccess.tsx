import { strings } from '../../shared/strings.tr';

const { noAccess } = strings.jobs;

/** The Viewer (R8, AC-9): the page says so and leads back to the scorecard. */
export function JobsNoAccess() {
  return (
    <section className="panel panel-empty" aria-labelledby="is-erisim-yok">
      <h2 id="is-erisim-yok">{noAccess.title}</h2>
      <p>{noAccess.text}</p>
      <a className="secondary" href="#/">
        {noAccess.back}
      </a>
    </section>
  );
}
