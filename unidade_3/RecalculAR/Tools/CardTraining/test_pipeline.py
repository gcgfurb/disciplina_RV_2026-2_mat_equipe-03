import tempfile, unittest
from pathlib import Path
import numpy as np
from contract import Reader,sequence,preprocess,decode
from generate_dataset import generate
from validate_dataset import validate

class Tests(unittest.TestCase):
    def box(self,cls=0,x=.2,score=1):return (cls,score,(x,.4,.12,.2))
    def test_sequence_contract(self):
        self.assertEqual(sequence([self.box(2,.6),self.box(0,.15)]),(0,2))
        self.assertEqual(sequence([self.box(),self.box(x=.201,score=.8)]),(0,))
        for boxes in [[],[self.box(score=.5)],[self.box(x=.09)],[self.box(),self.box(2,.28)],
            [self.box(i,.12+.18*i) for i in range(4)]]:self.assertIsNone(sequence(boxes))
    def test_readiness(self):
        r=Reader()
        for i in range(2):r.submit([self.box()],i*.2);self.assertFalse(r.ready(i*.2))
        r.submit([self.box()],.4);self.assertTrue(r.ready(.4));self.assertFalse(r.ready(1.3))
        r.submit([self.box(2)],.6);self.assertFalse(r.ready(.6))
        r.submit([],.8);self.assertIsNone(r.value)
    def test_channels_padding_and_decode(self):
        rgb=np.zeros((100,200,3),np.uint8);rgb[:,:,0]=255
        tensor,t=preprocess(rgb);self.assertEqual(tensor.shape,(1,3,640,640))
        np.testing.assert_allclose(tensor[0,:,0,0],[114/255]*3,atol=1e-6)
        np.testing.assert_equal(tensor[0,:,320,320],[1,0,0])
        raw=np.zeros((1,8,8400),np.float32);raw[0,:4,0]=[320,320,100,100];raw[0,4,0]=.9
        d=decode(raw,t);self.assertEqual(len(d),1);self.assertEqual(d[0][0],0)
        with self.assertRaises(ValueError):decode(np.zeros((1,84,8400)),t)
    def test_generator_integrity_and_reproducibility(self):
        artwork=Path(__file__).parent/'artwork'
        with tempfile.TemporaryDirectory() as tmp:
            a=Path(tmp)/'a';b=Path(tmp)/'b';generate(a,artwork,[60,40,40]);generate(b,artwork,[60,40,40])
            report=validate(a);self.assertEqual(report['test']['valid'],20)
            for split in ['train','val','test']:self.assertEqual((a/f'{split}.jsonl').read_bytes(),(b/f'{split}.jsonl').read_bytes())
if __name__=='__main__':unittest.main()
