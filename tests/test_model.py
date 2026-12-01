import datetime as dt
import sqlite3
import tempfile
import unittest
from contextlib import closing
from pathlib import Path

import model


class EnergyTest(unittest.TestCase):
    def setUp(self):
        tmp=tempfile.TemporaryDirectory()
        self.addCleanup(tmp.cleanup)
        self.path=Path(tmp.name)/'test.sqlite'
        model.init(self.path)
        self.db=model.connect(self.path)
        self.addCleanup(self.db.close)
        self.state=model.state(self.db,'admin')
        self.rid=next(c['id'] for c in self.state['catalog'] if c['kind']=='resource')
        self.base=self.db.execute('SELECT value FROM reading WHERE branch_id=1 AND resource_id=? ORDER BY day DESC LIMIT 1',(self.rid,)).fetchone()[0]

    def reading(self,n=10,**kw):
        return dict({'branch_id':1,'resource_id':self.rid,'day':'2026-11-01','value':self.base+n},**kw)

    def save(self,kind,data,role='admin'):
        with self.db:
            self.db.execute('BEGIN IMMEDIATE')
            model.save(self.db,kind,data,role)

    def test_seed_and_idempotence(self):
        model.init(self.path)
        self.assertEqual(len(self.state['readings']),432)
        self.assertEqual(len(model.state(self.db,'admin')['branches']),12)
        self.assertEqual(round(sum(x['cost'] for x in self.state['monthly']['2026-10']),2),523925.42)
        self.assertTrue(all(x['complete'] for x in self.state['monthly']['2026-10']))

    def test_increment_and_tariff_snapshot(self):
        self.save('readings',self.reading())
        self.save('catalog',dict(kind='resource',id=self.rid,name='Электроэнергия',unit='кВт·ч',rate=10))
        self.save('readings',self.reading(12,day='2026-11-02'))
        with closing(model.connect(self.path)) as db:
            state=model.state(db,'admin')
        self.assertEqual([r['cost'] for r in state['readings'][:2]],[20,72.50])
        self.assertFalse(state['monthly']['2026-11'][0]['complete'])

    def test_atomic_import(self):
        with self.assertRaises(ValueError):
            self.save('readings',{'rows':[self.reading(),self.reading()]})
        self.assertEqual(len(model.state(self.db,'admin')['readings']),432)

    def test_decreasing_and_backdated_counters(self):
        for d in [self.reading(-1),self.reading(1,day='2026-10-25')]:
            with self.assertRaises(ValueError):
                self.save('readings',d)

    def test_staff_and_region_scopes(self):
        self.assertEqual([b['id'] for b in model.branches(self.db,'staff')],[1])
        region=model.state(self.db,'region')
        self.assertTrue(all(b['region']=='Московская область' for b in region['branches']))
        for key in ['readings','tasks']:
            self.assertLessEqual({r['branch_id'] for r in region[key]},{b['id'] for b in region['branches']})
        with self.assertRaises(PermissionError):
            self.save('readings',self.reading(branch_id=2),'staff')
        with self.assertRaises(PermissionError):
            self.save('readings',self.reading(),'head')
        with self.assertRaises(PermissionError):
            self.save('complete',{'id':2},'staff')
        self.save('complete',{'id':1},'staff')
        self.assertEqual(self.db.execute('SELECT done FROM task WHERE id=1').fetchone()[0],1)

    def test_custom_parameter(self):
        self.save('catalog',dict(kind='param',name='Есть пандус',dtype='bool'))
        pid=self.db.execute("SELECT id FROM catalog WHERE name='Есть пандус'").fetchone()[0]
        b=dict(self.state['branches'][0],params={str(pid):'Да'})
        self.save('branches',b)
        self.assertEqual(model.branches(self.db,'admin')[0]['params'][str(pid)],'Да')
        b['params'][str(pid)]='неизвестно'
        with self.assertRaises(ValueError):
            self.save('branches',b)

    def test_new_branch_initial_reading(self):
        b=dict(self.state['branches'][0],code='000007')
        del b['id']
        self.save('branches',b)
        bid=self.db.execute("SELECT id FROM branch WHERE code='000007'").fetchone()[0]
        self.save('readings',self.reading(branch_id=bid))
        first=model.state(self.db,'admin')['readings'][0]
        self.assertIsNone(first['cost'])
        self.assertIsNone(first['usage'])

if __name__=='__main__':
    unittest.main()
